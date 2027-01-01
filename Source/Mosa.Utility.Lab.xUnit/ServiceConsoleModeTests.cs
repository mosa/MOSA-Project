// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Mosa.Tool.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ServiceConsoleModeTests
{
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
			args.Add("-no-power-registry");

		using var process = Start(args.ToArray());

		try
		{
			Assert.StartsWith("Mosa.Tool.Lab home=", await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)));
			Assert.False(process.HasExited);
			using (var client = new TcpClient("127.0.0.1", port))
			using (var reader = new StreamReader(client.GetStream()))
			using (var writer = new StreamWriter(client.GetStream()) { AutoFlush = true })
			{
				Assert.StartsWith("* lab ready", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
				var acknowledgement = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
				Assert.StartsWith("Connection accepted: session=", acknowledgement);
				Assert.Contains(" from=127.0.0.1:", acknowledgement);
				await writer.WriteLineAsync("list devices");
				var lines = new List<string>();
				string line;

				do
				{
					line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
					Assert.NotNull(line);
					lines.Add(line);
				}
				while (!line.StartsWith("OK") && !line.StartsWith("ERR"));

				Assert.Equal(noAutorun ? "OK devices=0" : "OK devices=1", lines[^1]);
			}

			Assert.False(process.HasExited);
			using var shutdown = Start("-shutdown", "-host", "127.0.0.1", "-port", port.ToString());
			await shutdown.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(0, shutdown.ExitCode);
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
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
		using var process = Start(mode, "-no-power-registry");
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
	public async Task DoubleDashOptionsAreRejected(string mode, string option)
	{
		using var process = Start(mode, option, "unused");
		await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));

		Assert.Equal(2, process.ExitCode);
		var usage = mode == "connect" ? await process.StandardOutput.ReadToEndAsync() : await process.StandardError.ReadToEndAsync();
		Assert.Contains("Usage:", usage);
		Assert.DoesNotContain("--", usage);
	}

	[Fact]
	public async Task SecondServiceStartIsANoop()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		var port = UnusedPort();

		try
		{
			using var host = LabHost.Start(new LabOptions(home, port, null, null, false));
			var record = File.ReadAllText(new LabHome(home).InstanceRecordPath);
			var files = Directory.GetFiles(home).OrderBy(path => path).ToArray();
			using var process = Start("-service", "-home", home, "-port", port.ToString());
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(0, process.ExitCode);
			Assert.Equal(record, File.ReadAllText(new LabHome(home).InstanceRecordPath));
			Assert.Equal(files, Directory.GetFiles(home).OrderBy(path => path).ToArray());
			Assert.False(host.Completion.IsCompleted);
			using var client = new TcpClient("127.0.0.1", port);
			using var reader = new StreamReader(client.GetStream());
			Assert.StartsWith("* lab ready", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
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
		// Reserve only UDP: Lab uses the same port for talkback, but TCP remains
		// closed and refuses connections instead of leaving them pending.
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		using var reservation = new UdpClient(new IPEndPoint(IPAddress.Any, port));
		listener.Stop();
		var clock = Stopwatch.StartNew();
		using var process = Start("-shutdown", "-host", "127.0.0.1", "-port", port.ToString());
		await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
		var error = await process.StandardError.ReadToEndAsync();
		Assert.True(process.ExitCode == 0, $"Shutdown exited with {process.ExitCode}: {error}");
		Assert.True(clock.Elapsed < TimeSpan.FromSeconds(4));
	}

	[Fact]
	public async Task ConsoleWaitsAtLeastFiveSecondsBeforeStartupTimeout()
	{
		var clock = Stopwatch.StartNew();
		using var process = Start("-console", "-host", "127.0.0.1", "-port", UnusedPort().ToString());
		await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
		Assert.Equal(2, process.ExitCode);
		Assert.True(clock.Elapsed >= TimeSpan.FromSeconds(5));
		Assert.Contains("timed out", await process.StandardOutput.ReadToEndAsync());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ConsoleRequiresGreetingFromListeningPort(bool script)
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var args = new List<string> { "-console", "-host", "127.0.0.1", "-port", port.ToString() };

		if (script)
			args.AddRange(new[] { "-script", "unused.script" });

		using var process = Start(args.ToArray());

		try
		{
			var clock = Stopwatch.StartNew();
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
			Assert.Equal(2, process.ExitCode);
			Assert.True(clock.Elapsed >= TimeSpan.FromSeconds(5));
			var output = script ? await process.StandardError.ReadToEndAsync() : await process.StandardOutput.ReadToEndAsync();
			Assert.Contains("timed out", output);
		}
		finally
		{
			listener.Stop();

			if (!process.HasExited)
				process.Kill(true);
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
			await Task.Delay(500);
			using var host = LabHost.Start(new LabOptions(home, port, null, null, false));
			await process.StandardInput.WriteLineAsync("exit");
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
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
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal(0, process.ExitCode);
			await host.Completion.WaitAsync(TimeSpan.FromSeconds(5));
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
		var server = Task.Run(async () =>
		{
			using var client = await listener.AcceptTcpClientAsync();
			var stream = client.GetStream();
			await stream.WriteAsync("* lab ready tool=Lab version=1 instance=test home=home port=1\n"u8.ToArray());
			using var reader = new StreamReader(stream);
			Assert.Equal("shutdown", await reader.ReadLineAsync());
			await Task.Delay(1500);
			await stream.WriteAsync("OK lab shutting-down\n"u8.ToArray());
		});

		try
		{
			Assert.Equal(0, await Program.ShutdownAsync("127.0.0.1", port));
			await server.WaitAsync(TimeSpan.FromSeconds(5));
		}
		finally
		{
			listener.Stop();
		}
	}

	[Fact]
	public async Task ShutdownRejectsConnectedServiceWithoutAcknowledgement()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		var server = Task.Run(async () =>
		{
			using var client = await listener.AcceptTcpClientAsync();
			var stream = client.GetStream();
			await stream.WriteAsync("* lab ready tool=Lab version=1 instance=test home=home port=1\n"u8.ToArray());
			using var reader = new StreamReader(stream);
			Assert.Equal("shutdown", await reader.ReadLineAsync());
			await Task.Delay(TimeSpan.FromSeconds(6));
		});

		try
		{
			Assert.Equal(2, await Program.ShutdownAsync("127.0.0.1", port));
		}
		finally
		{
			listener.Stop();
			await server.WaitAsync(TimeSpan.FromSeconds(10));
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
		var server = Task.Run(async () =>
		{
			using var client = await listener.AcceptTcpClientAsync();
			var stream = client.GetStream();
			await stream.WriteAsync("* lab ready tool=Lab version=1 instance=test home=home port=1\n"u8.ToArray());
			using var reader = new StreamReader(stream);
			Assert.Equal("shutdown", await reader.ReadLineAsync());
			if (response.Length != 0)
				await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(response));
		});

		try
		{
			Assert.Equal(expected, await Program.ShutdownAsync("127.0.0.1", port));
			await server.WaitAsync(TimeSpan.FromSeconds(5));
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
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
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

			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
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
			using var socket = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10));
			using var reader = new StreamReader(socket.GetStream());
			using var writer = new StreamWriter(socket.GetStream()) { AutoFlush = true };
			await writer.WriteLineAsync("* lab ready tool=Lab version=1 instance=test home=home port=" + port);
			Assert.Equal("run device=vm", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));

			if (expected != 2)
				await writer.WriteLineAsync("OK device=vm run=1 started");

			await writer.WriteLineAsync(response);
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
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
			await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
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
