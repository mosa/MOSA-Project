// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Mosa.Tool.Lab;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class ServiceConsoleModeTests : IDisposable
{
	private readonly SocketTestSession session;

	public ServiceConsoleModeTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	private Task WaitForExitAsync(Process process) => session.RunAsync("lab process exit", token => process.WaitForExitAsync(token));

	// A pending pipe read may ignore its token, so the deadline also ends the process to close the pipe.
	private Task<string> ReadOutputLineAsync(Process process) => session.RunAsync("lab process output", async token =>
	{
		using var registration = token.Register(() => process.Kill(true));
		var line = await process.StandardOutput.ReadLineAsync(token).AsTask();
		token.ThrowIfCancellationRequested();
		return line;
	});

	private static int UnusedPort()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		return port;
	}

	private static Process Start(params string[] args)
	{
		var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, CreateNoWindow = true };
		start.ArgumentList.Add(typeof(InteractiveConnection).Assembly.Location);

		foreach (var arg in args)
			start.ArgumentList.Add(arg);

		return Process.Start(start) ?? throw new InvalidOperationException("Could not start lab process.");
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task ServiceRunsUntilShutdownAndHonorsAutorun(bool noAutorun, bool noPowerRegistry)
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		var port = UnusedPort();
		Directory.CreateDirectory(home);
		File.WriteAllText(Path.Combine(home, "lab.script"), "register name=vm kind=virtual-qemu platform=x86\n");
		var args = new List<string> { "-service", "-home", home, "-port", port.ToString(), "-bind", "127.0.0.1", "-no-template-library" };

		if (noAutorun)
			args.Add("-no-autorun");

		if (noPowerRegistry)
			args.Add("--power-registry");

		using var process = Start(args.ToArray());

		try
		{
			Assert.StartsWith("Mosa.Tool.Lab home=", await ReadOutputLineAsync(process));
			Assert.False(process.HasExited);
			using (var client = new TcpClient())
			{
				await session.ConnectLabAsync(client, port);
				using var reader = new StreamReader(client.GetStream());
				using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
				Assert.StartsWith("* lab ready", await session.ReadLineAsync(reader));
				var acknowledgement = await ReadOutputLineAsync(process);
				Assert.StartsWith("Connection accepted: session=", acknowledgement);
				Assert.Contains(" from=127.0.0.1:", acknowledgement);
				await session.WriteLineAsync(writer, "list devices");
				var lines = new List<string>();
				string line;

				do
				{
					line = await session.ReadLineAsync(reader);
					Assert.NotNull(line);
					lines.Add(line);
				}
				while (!line.StartsWith("OK") && !line.StartsWith("ERR"));

				Assert.Equal(noAutorun ? "OK devices=0" : "OK devices=1", lines[^1]);
			}

			Assert.False(process.HasExited);
			using var shutdown = Start("-shutdown", "-host", "127.0.0.1", "-port", port.ToString());
			await WaitForExitAsync(shutdown);
			Assert.Equal(0, shutdown.ExitCode);
			await WaitForExitAsync(process);
			Assert.Equal(0, process.ExitCode);
		}
		finally
		{
			if (!process.HasExited)
				process.Kill(true);

			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData("-console")]
	[InlineData("-shutdown")]
	public async Task PowerRegistryFlagIsServiceOnly(string mode)
	{
		using var process = Start(mode, "--power-registry");
		await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
		Assert.Equal(2, process.ExitCode);
	}

	[Theory]
	[InlineData("-service", "--home")]
	[InlineData("-service", "--port")]
	[InlineData("-service", "--bind")]
	[InlineData("-service", "--no-autorun")]
	[InlineData("-service", "--no-template-library")]
	[InlineData("-service", "--no-power-registry")]
	[InlineData("-console", "--host")]
	[InlineData("-console", "--port")]
	[InlineData("-console", "--script")]
	[InlineData("-console", "--set")]
	[InlineData("-console", "--exit-on-disconnect")]
	[InlineData("-shutdown", "--host")]
	[InlineData("connect", "--host")]
	[InlineData("connect", "--port")]
	[InlineData("connect", "--exit-on-disconnect")]
	public void DoubleDashOptionsAreRejected(string mode, string option)
	{
		using var output = new StringWriter();
		var original = mode == "connect" ? Console.Out : Console.Error;

		try
		{
			if (mode == "connect")
				Console.SetOut(output);
			else
				Console.SetError(output);

			Assert.Equal(2, Program.Main(new[] { mode, option, "unused" }));
			Assert.Contains("Usage:", output.ToString());
			Assert.DoesNotContain(option, output.ToString());
		}
		finally
		{
			if (mode == "connect")
				Console.SetOut(original);
			else
				Console.SetError(original);
		}
	}

	[Theory]
	[InlineData("-console", "--host")]
	[InlineData("connect", "--host")]
	public async Task DoubleDashOptionsAreRejectedByProcess(string mode, string option)
	{
		using var process = Start(mode, option, "unused");
		await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));

		Assert.Equal(2, process.ExitCode);
		var usage = mode == "connect" ? await process.StandardOutput.ReadToEndAsync() : await process.StandardError.ReadToEndAsync();
		Assert.Contains("Usage:", usage);
		Assert.DoesNotContain(option, usage);
	}

	[Fact]
	public async Task SecondServiceStartIsANoop()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, false));
			var port = host.BoundPort;
			var record = File.ReadAllText(new LabHome(home).InstanceRecordPath);
			var files = Directory.GetFiles(home).OrderBy(path => path).ToArray();
			using var process = Start("-service", "-home", home, "-port", port.ToString());
			await WaitForExitAsync(process);
			Assert.Equal(0, process.ExitCode);
			Assert.Equal(record, File.ReadAllText(new LabHome(home).InstanceRecordPath));
			Assert.Equal(files, Directory.GetFiles(home).OrderBy(path => path).ToArray());
			Assert.False(host.Completion.IsCompleted);
			using var client = new TcpClient();
			await session.ConnectLabAsync(client, port);
			using var reader = new StreamReader(client.GetStream());
			Assert.StartsWith("* lab ready", await session.ReadLineAsync(reader));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task ShutdownWithoutServiceDoesNotWait()
	{
		var clock = Stopwatch.StartNew();
		using var process = Start("-shutdown", "-host", "127.0.0.1", "-port", UnusedPort().ToString());
		await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
		var error = await process.StandardError.ReadToEndAsync();
		Assert.True(process.ExitCode == 0, $"Shutdown exited with {process.ExitCode}: {error}");
		Assert.True(clock.Elapsed < TimeSpan.FromSeconds(4));
	}

	[Fact]
	public async Task ShutdownTreatsConnectTimeoutAsAbsentService()
	{
		// TEST-NET-1 is reserved for documentation and does not provide a Lab
		// service. The one-second connect budget must expire before this returns.
		Assert.Equal(0, await Program.ShutdownAsync("192.0.2.1", 65000).WaitAsync(TimeSpan.FromSeconds(4)));
	}

	[Fact]
	public async Task ConsoleWaitsAtLeastFiveSecondsBeforeStartupTimeout()
	{
		var port = UnusedPort().ToString();

		async Task CheckModeAsync(bool script)
		{
			var clock = Stopwatch.StartNew();
			using var process = script
				? Start("-console", "-host", "127.0.0.1", "-port", port, "-script", "unused.script")
				: Start("-console", "-host", "127.0.0.1", "-port", port);

			try
			{
				await WaitForExitAsync(process);
				Assert.Equal(2, process.ExitCode);
				Assert.True(clock.Elapsed >= TimeSpan.FromSeconds(5));
				var output = script ? await process.StandardError.ReadToEndAsync() : await process.StandardOutput.ReadToEndAsync();
				Assert.Contains("timed out", output);
			}
			finally
			{
				if (!process.HasExited)
					process.Kill(true);
			}
		}

		await Task.WhenAll(CheckModeAsync(false), CheckModeAsync(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ConsoleRequiresGreetingFromListeningPort(bool script)
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var startupWait = TimeSpan.FromMilliseconds(250);
		var connectionTimeout = TimeSpan.FromMilliseconds(100);
		using var output = new StringWriter();
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var server = session.RunAsync("ungreeted connection", async token =>
		{
			using var client = await listener.AcceptTcpClientAsync(token);
			await release.Task.WaitAsync(token);
		});

		try
		{
			var clock = Stopwatch.StartNew();
			int result;

			if (script)
			{
				result = await Program.RunScriptAsync("127.0.0.1", port, "unused.script", new Dictionary<string, string>(), startupWait, connectionTimeout, output);
			}
			else
			{
				using var console = new InteractiveConnection("127.0.0.1", port, false, TextReader.Null, output,
					value => value, _ => true, () => null, startupWait: startupWait, connectionTimeout: connectionTimeout);
				result = await console.RunAsync();
			}

			Assert.Equal(2, result);
			Assert.True(clock.Elapsed >= startupWait);
			Assert.Contains("timed out", output.ToString());
		}
		finally
		{
			release.TrySetResult();
			listener.Stop();
			await server;
		}
	}

	[Fact]
	public async Task ConsoleConnectsWhenServiceStartsDuringWait()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		var port = UnusedPort();
		using var process = Start("-console", "-host", "127.0.0.1", "-port", port.ToString());

		try
		{
			Assert.Contains("not connected", await ReadOutputLineAsync(process));
			using var host = LabHost.Start(new LabOptions(home, port, null, null, false));
			await process.StandardInput.WriteLineAsync("exit");
			await WaitForExitAsync(process);
			Assert.Equal(0, process.ExitCode);
			Assert.Contains("(connected)", await process.StandardOutput.ReadToEndAsync());
			Assert.False(host.Completion.IsCompleted);
		}
		finally
		{
			if (!process.HasExited)
				process.Kill(true);

			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShutdownCommandStopsRunningService(bool explicitLocalhost)
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, false));
			var args = new List<string> { "-shutdown", "-port", host.BoundPort.ToString() };

			if (explicitLocalhost)
				args.AddRange(new[] { "-host", "localhost" });

			using var process = Start(args.ToArray());
			await WaitForExitAsync(process);
			Assert.Equal(0, process.ExitCode);
			await session.RunAsync("lab host shutdown", token => host.Completion.WaitAsync(token));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task ShutdownWaitsForDelayedAcknowledgement()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var acknowledge = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var server = session.RunAsync("fake lab service", async token =>
		{
			using var client = await listener.AcceptTcpClientAsync(token);
			var stream = client.GetStream();
			await stream.WriteAsync("* lab ready tool=Lab version=1 instance=test home=home port=1\n"u8.ToArray(), token);
			using var reader = new StreamReader(stream);
			Assert.Equal("shutdown", await reader.ReadLineAsync(token));
			received.SetResult();
			await acknowledge.Task.WaitAsync(token);
			await stream.WriteAsync("OK lab shutting-down\n"u8.ToArray(), token);
		});

		try
		{
			var shutdown = Program.ShutdownAsync("127.0.0.1", port);
			await session.RunAsync("shutdown request", token => received.Task.WaitAsync(token));
			Assert.False(shutdown.IsCompleted);
			acknowledge.SetResult();
			Assert.Equal(0, await shutdown);
			await server;
		}
		finally
		{
			acknowledge.TrySetResult();
			listener.Stop();
			await server;
		}
	}

	[Fact]
	public async Task ShutdownRejectsConnectedServiceWithoutAcknowledgement()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var server = session.RunAsync("fake lab service", async token =>
		{
			using var client = await listener.AcceptTcpClientAsync(token);
			var stream = client.GetStream();
			await stream.WriteAsync("* lab ready tool=Lab version=1 instance=test home=home port=1\n"u8.ToArray(), token);
			using var reader = new StreamReader(stream);
			Assert.Equal("shutdown", await reader.ReadLineAsync(token));
			await release.Task.WaitAsync(token);
		});

		try
		{
			Assert.Equal(2, await Program.ShutdownAsync("127.0.0.1", port));
		}
		finally
		{
			release.TrySetResult();
			listener.Stop();
			await server;
		}
	}

	[Theory]
	[InlineData("ERR shutdown rejected\n", 2)]
	[InlineData("", 2)]
	public async Task ShutdownRejectsErrorOrMissingAcknowledgement(string response, int expected)
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var server = session.RunAsync("fake lab service", async token =>
		{
			using var client = await listener.AcceptTcpClientAsync(token);
			var stream = client.GetStream();
			await stream.WriteAsync("* lab ready tool=Lab version=1 instance=test home=home port=1\n"u8.ToArray(), token);
			using var reader = new StreamReader(stream);
			Assert.Equal("shutdown", await reader.ReadLineAsync(token));
			if (response.Length != 0)
				await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(response), token);
		});

		try
		{
			Assert.Equal(expected, await Program.ShutdownAsync("127.0.0.1", port));
			await server;
		}
		finally
		{
			listener.Stop();
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ScriptConsoleUsesServiceAndExitsWithoutStoppingIt(bool explicitLocalhost)
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var script = Path.Combine(root, "setup.script");
			await File.WriteAllTextAsync(script, "register name=@name kind=virtual-qemu platform=x86\nexit\ninvalid-command\n");
			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, false));
			var args = new List<string> { "-port", host.BoundPort.ToString(), "-script", script, "-set", "name=vm" };

			if (explicitLocalhost)
				args.AddRange(new[] { "-host", "localhost" });

			using var process = Start(args.ToArray());
			await WaitForExitAsync(process);
			Assert.Equal(0, process.ExitCode);
			Assert.Contains("registered", await process.StandardOutput.ReadToEndAsync());
			Assert.NotNull(host.Devices.Find("vm"));
			Assert.False(host.Completion.IsCompleted);
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, true);
		}
	}

	[Fact]
	public async Task LocalhostConnectsToIpv6OnlyService()
	{
		if (!Socket.OSSupportsIPv6)
			return;

		var root = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var script = Path.Combine(root, "status.script");
			await File.WriteAllTextAsync(script, "list devices\n");
			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, "::1", null, false));
			using var process = Start("-console", "-host", "localhost", "-port", host.BoundPort.ToString(), "-script", script);

			await WaitForExitAsync(process);
			Assert.Equal(0, process.ExitCode);
			Assert.Contains("OK devices=0", await process.StandardOutput.ReadToEndAsync());
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, true);
		}
	}

	[Theory]
	[InlineData("OK device=vm run=1 result=PASS duration=1", 0)]
	[InlineData("ERR run-failed device=vm run=1 result=FAIL stage=boot", 1)]
	[InlineData("ERR unknown-device no-such-device", 2)]
	public async Task ScriptVerdictIsTheConsoleExitCode(string response, int expected)
	{
		var path = Path.Combine(Path.GetTempPath(), "MosaLabScript-" + Guid.NewGuid().ToString("N"));
		await File.WriteAllTextAsync(path, "run device=vm\n");
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		using var process = Start("-console", "-host", "127.0.0.1", "-port", port.ToString(), "-script", path);

		try
		{
			using var socket = await session.AcceptAsync(listener);
			using var reader = new StreamReader(socket.GetStream());
			using var writer = new StreamWriter(socket.GetStream()) { AutoFlush = true };
			await session.WriteLineAsync(writer, "* lab ready tool=Lab version=1 instance=test home=home port=" + port);
			Assert.Equal("run device=vm", await session.ReadLineAsync(reader));

			if (expected != 2)
				await session.WriteLineAsync(writer, "OK device=vm run=1 started");

			await session.WriteLineAsync(writer, response);
			await WaitForExitAsync(process);
			Assert.Equal(expected, process.ExitCode);
			Assert.Contains(response, await process.StandardOutput.ReadToEndAsync());
		}
		finally
		{
			listener.Stop();

			if (!process.HasExited)
				process.Kill(true);

			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("-console", "quit", false)]
	[InlineData("-console", "quit", true)]
	[InlineData("connect", "exit", false)]
	[InlineData("connect", "exit", true)]
	public async Task ConsoleExitLeavesServiceRunning(string mode, string command, bool explicitLocalhost)
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, false));
			var args = new List<string> { mode, "-port", host.BoundPort.ToString() };

			if (explicitLocalhost)
				args.AddRange(new[] { "-host", "LOCALHOST" });

			using var process = Start(args.ToArray());
			await process.StandardInput.WriteLineAsync(command);
			await WaitForExitAsync(process);
			Assert.Equal(0, process.ExitCode);
			Assert.Contains("(connected)", await process.StandardOutput.ReadToEndAsync());
			Assert.False(host.Completion.IsCompleted);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}
}
