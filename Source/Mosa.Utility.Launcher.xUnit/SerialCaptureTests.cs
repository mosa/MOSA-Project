// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public class SerialCaptureTests
{
	private static readonly MethodInfo CaptureMethod = typeof(Starter)
		.GetMethod("CaptureSerial", BindingFlags.NonPublic | BindingFlags.Static);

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

		Assert.True(client.Connect("127.0.0.1", (ushort)((IPEndPoint)listener.LocalEndpoint).Port));

		using var server = await listener.AcceptTcpClientAsync();
		var send = Task.Run(async () =>
		{
			await server.GetStream().WriteAsync(Encoding.UTF8.GetBytes("before ##PA"));
			await Task.Delay(100);
			await server.GetStream().WriteAsync(Encoding.UTF8.GetBytes("SS##\n"));
			await Task.Delay(100);
			await server.GetStream().WriteAsync(Encoding.UTF8.GetBytes("after"));
			await Task.Delay(1000);
		});
		var serial = new StringBuilder();
		var errors = new List<string>();
		using var process = Process.GetCurrentProcess();
		CaptureMethod.Invoke(null, new object[] { process, client, 3, serial, errors });
		await send;

		Assert.Empty(errors);
		Assert.Equal("before ##PASS##\nafter", serial.ToString());
	}

	[Fact]
	public async Task TimeoutDoesNotTreatIncompleteSerialOutputAsSuccess()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new SimpleTCP();

		Assert.True(client.Connect("127.0.0.1", (ushort)((IPEndPoint)listener.LocalEndpoint).Port));

		using var server = await listener.AcceptTcpClientAsync();
		await server.GetStream().WriteAsync(Encoding.UTF8.GetBytes("partial"));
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

		Assert.True(client.Connect("127.0.0.1", (ushort)((IPEndPoint)listener.LocalEndpoint).Port));

		using var server = await listener.AcceptTcpClientAsync();
		await server.GetStream().WriteAsync(Encoding.UTF8.GetBytes("completed without a marker"));
		server.Client.Shutdown(SocketShutdown.Send);
		using var process = Process.Start(new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true, CreateNoWindow = true });
		await process.WaitForExitAsync();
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

		Assert.True(client.Connect("127.0.0.1", (ushort)((IPEndPoint)listener.LocalEndpoint).Port));

		using var server = await listener.AcceptTcpClientAsync();

		await server.GetStream().WriteAsync(Encoding.UTF8.GetBytes("first\nsecond\npartial"));
		server.Client.Shutdown(SocketShutdown.Send);

		var timer = Stopwatch.StartNew();

		while (client.IsConnected && timer.Elapsed < TimeSpan.FromSeconds(3))
			await Task.Delay(10);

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

		Assert.True(client.Connect("127.0.0.1", (ushort)((IPEndPoint)listener.LocalEndpoint).Port));

		using var server = await listener.AcceptTcpClientAsync();

		await server.GetStream().WriteAsync(Encoding.UTF8.GetBytes("partial"));
		server.Client.Shutdown(SocketShutdown.Send);

		var serial = new StringBuilder();
		var errors = new List<string>();
		using var process = Process.GetCurrentProcess();

		CaptureMethod.Invoke(null, new object[] { process, client, 3, serial, errors });

		Assert.Equal("partial", serial.ToString());
		Assert.Contains("Serial connection closed before the VM completed.", errors);
	}
}
