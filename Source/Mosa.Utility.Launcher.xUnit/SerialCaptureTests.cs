// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Launcher.xUnit;

public class SerialCaptureTests
{
	private readonly ITestOutputHelper output;

	public SerialCaptureTests(ITestOutputHelper output) => this.output = output;

	private static readonly MethodInfo CaptureMethod = typeof(Starter)
		.GetMethod("CaptureSerial", BindingFlags.NonPublic | BindingFlags.Static);
	private static readonly MethodInfo CaptureLogMethod = typeof(Starter)
		.GetMethod("CaptureSerialLog", BindingFlags.NonPublic | BindingFlags.Static);
	private static readonly MethodInfo NextPortMethod = typeof(Starter)
		.GetMethod("NextSerialPort", BindingFlags.NonPublic | BindingFlags.Static);
	private static readonly MethodInfo StartProcessMethod = typeof(Starter)
		.GetMethod("StartProcess", BindingFlags.NonPublic | BindingFlags.Instance);
	private static readonly MethodInfo RetryStartupMethod = typeof(Starter)
		.GetMethod("ShouldRetrySerialStartup", BindingFlags.NonPublic | BindingFlags.Static);

	[Fact]
	public void ValidationBeforeCaptureRejectsStaleLog()
	{
		var settings = new Mosa.Utility.Configuration.MosaSettings { SerialValidateRules = "rules.txt" };
		var starter = new Starter(settings, new Mosa.Compiler.Framework.CompilerHooks());

		Assert.Throws<InvalidOperationException>(() => starter.ValidateSerialLog());
	}

	[Fact]
	public async Task CapturesOutputAfterMarkerBeforeEvaluating()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new SimpleTCP();
		await using var session = new SocketTestSession(output.WriteLine);

		await ConnectAsync(session, client, (IPEndPoint)listener.LocalEndpoint);

		using var server = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		var send = Task.Run(async () =>
		{
			await WriteAsync(session, server, "before ##PA");
			await Task.Delay(100);
			await WriteAsync(session, server, "SS##\n");
			await Task.Delay(100);
			await WriteAsync(session, server, "after");
			await Task.Delay(1000);
		});
		var serial = new StringBuilder();
		var errors = new List<string>();
		using var process = Process.GetCurrentProcess();
		CaptureMethod.Invoke(null, new object[] { process, client, 3, serial, errors });
		await session.RunAsync("serial sender", token => send.WaitAsync(token));

		Assert.Empty(errors);
		Assert.Equal("before ##PASS##\nafter", serial.ToString());
	}

	[Fact]
	public async Task TimeoutDoesNotTreatIncompleteSerialOutputAsSuccess()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new SimpleTCP();
		await using var session = new SocketTestSession(output.WriteLine);

		await ConnectAsync(session, client, (IPEndPoint)listener.LocalEndpoint);

		using var server = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		await WriteAsync(session, server, "partial");
		var serial = new StringBuilder();
		var errors = new List<string>();
		using var process = Process.GetCurrentProcess();
		CaptureMethod.Invoke(null, new object[] { process, client, 1, serial, errors });

		Assert.Equal("partial", serial.ToString());
		Assert.Contains(errors, error => error.Contains("timed out", StringComparison.Ordinal));
	}

	[Fact]
	public async Task ProcessExitCompletesWithoutPassMarker()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new SimpleTCP();
		await using var session = new SocketTestSession(output.WriteLine);

		await ConnectAsync(session, client, (IPEndPoint)listener.LocalEndpoint);

		using var server = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		await WriteAsync(session, server, "completed without a marker");
		server.Client.Shutdown(SocketShutdown.Send);
		using var process = Process.Start(new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true, CreateNoWindow = true });
		await session.RunAsync("process exit", token => process.WaitForExitAsync(token));
		Assert.Equal(0, process.ExitCode);
		var serial = new StringBuilder();
		var errors = new List<string>();
		CaptureMethod.Invoke(null, new object[] { process, client, 3, serial, errors });

		Assert.Empty(errors);
		Assert.Equal("completed without a marker", serial.ToString());
	}

	[Fact]
	public async Task SharedTransportPreservesLinesAndDetectsEndOfStream()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);

		listener.Start();

		using var client = new SimpleTCP();
		await using var session = new SocketTestSession(output.WriteLine);

		await ConnectAsync(session, client, (IPEndPoint)listener.LocalEndpoint);

		using var server = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");

		await WriteAsync(session, server, "first\nsecond\npartial");
		server.Client.Shutdown(SocketShutdown.Send);

		var timer = Stopwatch.StartNew();

		await session.RunAsync("serial disconnect", async token =>
		{
			while (client.IsConnected && timer.Elapsed < TimeSpan.FromSeconds(3))
				await Task.Delay(10, token);
		});

		Assert.False(client.IsConnected);
		Assert.True(client.HasLine);
		Assert.Equal("first", client.GetLine());
		Assert.Equal("second", client.GetLine());
		Assert.False(client.HasLine);
		Assert.Equal("partial", Encoding.UTF8.GetString(client.GetBytes()));
	}

	[Fact]
	public async Task PrematureSerialCloseDoesNotPassValidation()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);

		listener.Start();

		using var client = new SimpleTCP();
		await using var session = new SocketTestSession(output.WriteLine);

		await ConnectAsync(session, client, (IPEndPoint)listener.LocalEndpoint);

		using var server = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");

		await WriteAsync(session, server, "partial");
		server.Client.Shutdown(SocketShutdown.Send);

		var serial = new StringBuilder();
		var errors = new List<string>();
		using var process = Process.GetCurrentProcess();

		CaptureMethod.Invoke(null, new object[] { process, client, 3, serial, errors });

		Assert.Equal("partial", serial.ToString());
		Assert.Contains("Serial connection closed before the VM completed.", errors);
	}

	[Fact]
	public void QemuExitBeforeListenerIsDistinctFromConnectionTimeout()
	{
		var port = GetUnusedPort();
		using var process = CreateProcess(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
			OperatingSystem.IsWindows() ? ["/c", "echo qemu-start-failed 1>&2 & exit 23"] : ["-c", "echo qemu-start-failed >&2; exit 23"]);
		var starter = new Starter(new Mosa.Utility.Configuration.MosaSettings(), new Mosa.Compiler.Framework.CompilerHooks());
		var diagnostics = (List<string>)StartProcessMethod.Invoke(starter, new object[] { process });
		var errors = CaptureLog(process, port, 5000, out var output, diagnostics);

		Assert.Contains(errors, error => error.Contains("QEMU exited with code 23 before opening its serial listener", StringComparison.Ordinal));
		Assert.DoesNotContain(errors, error => error.Contains("Serial connection timed out", StringComparison.Ordinal));
		Assert.Contains(output, message => message.Contains("QEMU exited before launcher termination (exit code 23)", StringComparison.Ordinal));
		Assert.Contains(output, message => message.Contains("qemu-start-failed", StringComparison.Ordinal));
	}

	[Fact]
	public async Task DelayedListenerConnectsAndCapturesGuestOutput()
	{
		var port = GetUnusedPort();
		using var process = StartProcess(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
			OperatingSystem.IsWindows() ? ["/c", "ping -n 3 127.0.0.1 >nul"] : ["-c", "sleep 2"]);
		using var listener = new TcpListener(IPAddress.Loopback, port);
		await using var session = new SocketTestSession(output.WriteLine);
		var listenerTask = Task.Run(async () =>
		{
			await Task.Delay(300);
			listener.Start();
			using var server = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			await WriteAsync(session, server, "##PASS##\n");
			await Task.Delay(3000);
		});
		var errors = CaptureLog(process, port, 5000, out _);
		listener.Stop();
		await session.RunAsync("delayed listener", token => listenerTask.WaitAsync(token));

		Assert.Empty(errors);
	}

	[Fact]
	public void MissingListenerHasDistinctConnectionTimeout()
	{
		var port = GetUnusedPort();
		using var process = StartProcess(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
			OperatingSystem.IsWindows() ? ["/c", "ping -n 3 127.0.0.1 >nul"] : ["-c", "sleep 2"]);
		var errors = CaptureLog(process, port, 200, out _);

		Assert.Contains(errors, error => error.Contains("Serial connection timed out before QEMU opened its listener", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(49152, 49153)]
	[InlineData(64999, 49152)]
	[InlineData(0, 49152)]
	public void RetryPortStaysInEphemeralRange(ushort current, ushort expected)
	{
		Assert.Equal(expected, NextPortMethod.Invoke(null, new object[] { current }));
	}

	[Theory]
	[InlineData(false, false, true)]
	[InlineData(false, true, false)]
	[InlineData(true, true, false)]
	public void OnlyPreListenerStartupFailuresAreRetried(bool successful, bool listenerOpened, bool expected)
	{
		Assert.Equal(expected, RetryStartupMethod.Invoke(null, new object[] { successful, listenerOpened }));
	}

	private static async Task ConnectAsync(SocketTestSession session, SimpleTCP client, IPEndPoint endpoint)
	{
		Assert.True(await session.RunAsync($"serial connect to {endpoint}",
			token => Task.Run(() => client.Connect(endpoint.Address.ToString(), (ushort)endpoint.Port), token).WaitAsync(token)));
	}

	private static Task WriteAsync(SocketTestSession session, TcpClient server, string text)
		=> session.RunAsync("serial send", token => server.GetStream().WriteAsync(Encoding.UTF8.GetBytes(text), token).AsTask());

	private static List<string> CaptureLog(Process process, ushort port, int connectionTimeout, out List<string> output,
		List<string> diagnostics = null)
	{
		var messages = new List<string>();
		diagnostics ??= new List<string>();
		var logPath = Path.Combine(Path.GetTempPath(), $"mosa-serial-{Guid.NewGuid():N}.log");
		output = messages;
		var arguments = new object[]
		{
			process, "127.0.0.1", port, connectionTimeout, 1, logPath,
			(Action<string>)messages.Add, diagnostics, false
		};

		try
		{
			return (List<string>)CaptureLogMethod.Invoke(null, arguments);
		}
		finally
		{
			File.Delete(logPath);
		}
	}

	private static ushort GetUnusedPort()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		return (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
	}

	private static Process CreateProcess(string fileName, string[] arguments)
	{
		var startInfo = new ProcessStartInfo
		{
			FileName = fileName,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		};
		foreach (var argument in arguments)
			startInfo.ArgumentList.Add(argument);

		return new Process { StartInfo = startInfo };
	}

	private static Process StartProcess(string fileName, string[] arguments)
	{
		var process = CreateProcess(fileName, arguments);
		process.Start();
		return process;
	}
}
