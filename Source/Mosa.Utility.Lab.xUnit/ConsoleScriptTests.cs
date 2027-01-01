// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ConsoleScriptTests
{
	[Fact]
	public async Task ConsoleUsesGreetingVariablesAndDisplaysTraffic()
	{
		await RunScript("@name=default\n@mac=@random-mac\nshow @home @instance @port @name @sequence @mac\n", async (reader, writer) =>
		{
			Assert.Equal("list devices", await reader.ReadLineAsync());
			await writer.WriteLineAsync("# device=old mac=52-54-00-ff-ff-ff kind=virtual-qemu");
			await writer.WriteLineAsync("OK devices=1");
			var command = await reader.ReadLineAsync();
			Assert.StartsWith(@"show C:\lab home id-123 4101 passed 1 52-54-00-", command);
			await writer.WriteLineAsync("* device=vm stage=boot");
			await writer.WriteLineAsync("--- data kind=serial bytes=5");
			await writer.WriteAsync("hello\n--- end data\n");
			await writer.WriteLineAsync("OK done");
		}, 0, output =>
		{
			Assert.Contains("* lab ready", output);
			Assert.Contains("* device=vm stage=boot", output);
			Assert.Contains("hello", output);
			Assert.Contains("OK done", output);
		});
	}

	[Fact]
	public async Task DateAndTimeReadTheServiceClockForEachReference()
	{
		await RunScript("show @date @time @time @date\n", async (reader, writer) =>
		{
			foreach (var value in new[]
			{
				"2001-12-31T23:59:59.0000000-08:00",
				"2002-01-01T00:00:01.0000000-08:00",
				"2002-03-10T03:00:00.0000000-07:00",
				"1999-12-30T12:00:00.0000000+14:00",
			})
			{
				Assert.Equal("clock", await reader.ReadLineAsync());
				await writer.WriteLineAsync("OK local-time=" + value);
			}

			Assert.Equal("show 2001-12-31 00-00-01 03-00-00 1999-12-30", await reader.ReadLineAsync());
			await writer.WriteLineAsync("OK done");
		}, 0);
	}

	[Theory]
	[InlineData("ERR unknown-command clock")]
	[InlineData("OK local-time=invalid")]
	[InlineData("OK")]
	public async Task UnavailableServiceClockStopsWithError(string response)
	{
		await RunScript("# comment\nshow @time\n", async (reader, writer) =>
		{
			Assert.Equal("clock", await reader.ReadLineAsync());
			await writer.WriteLineAsync(response);
			Assert.Null(await reader.ReadLineAsync());
		}, 2, output => Assert.Contains("local clock", output));
	}

	[Fact]
	public async Task VerdictsBeforeAndBetweenRepliesAreNotCommandResponses()
	{
		await RunScript("run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await reader.ReadLineAsync());
			await writer.WriteLineAsync("ERR run-failed device=one run=1 result=FAIL stage=boot");
			await writer.WriteLineAsync("OK device=one run=1 started");
			await writer.WriteLineAsync("OK device=two run=2 started");
			Assert.Equal("show lab", await reader.ReadLineAsync());
			await writer.WriteLineAsync("OK device=two run=2 result=PASS duration=1");
			await writer.WriteLineAsync("OK lab");
		}, 1, output => Assert.Contains("result=FAIL", output));
	}

	[Theory]
	[InlineData("quit")]
	[InlineData("exit")]
	public async Task LocalExitDoesNotWaitOrSendExit(string exit)
	{
		await RunScript($"run device=one\n{exit}\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=one", await reader.ReadLineAsync());
			await writer.WriteLineAsync("OK device=one run=7 started");
			Assert.Null(await reader.ReadLineAsync());
		}, 0);
	}

	[Fact]
	public async Task LocalExitReportsAnAlreadyReceivedFailure()
	{
		await RunScript("run device=one\nexit\n", async (reader, writer) =>
		{
			Assert.Equal("run device=one", await reader.ReadLineAsync());
			await writer.WriteLineAsync("ERR run-failed device=one run=7 result=FAIL stage=boot");
			await writer.WriteLineAsync("OK device=one run=7 started");
			Assert.Null(await reader.ReadLineAsync());
		}, 1);
	}

	[Fact]
	public async Task BestEffortAndErrorsUseScriptExitCodes()
	{
		await RunScript("?unknown\nshow @missing\n", async (reader, writer) =>
		{
			Assert.Equal("unknown", await reader.ReadLineAsync());
			await writer.WriteLineAsync("ERR unknown-command unknown");
			Assert.Null(await reader.ReadLineAsync());
		}, 2, output => Assert.Contains("@missing", output));
	}

	[Fact]
	public async Task PartialMultiRunErrorStopsScriptAfterAllIssuanceReplies()
	{
		await RunScript("run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await reader.ReadLineAsync());
			await writer.WriteLineAsync("OK device=one run=1 started");
			await writer.WriteLineAsync("ERR device=two code=device-busy busy");
			Assert.Null(await reader.ReadLineAsync());
		}, 2);
	}

	[Fact]
	public async Task MultiRunStopsImmediatelyOnFirstDeviceError()
	{
		await RunScript("run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await reader.ReadLineAsync());
			await writer.WriteLineAsync("ERR device=one code=unknown-device not found");
			Assert.Null(await reader.ReadLineAsync());
		}, 2);
	}

	[Fact]
	public async Task BestEffortMultiRunDrainsAllDeviceReplies()
	{
		await RunScript("?run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await reader.ReadLineAsync());
			await writer.WriteLineAsync("ERR device=one code=unknown-device not found");
			await writer.WriteLineAsync("ERR device=two code=device-busy busy");
			Assert.Equal("show lab", await reader.ReadLineAsync());
			await writer.WriteLineAsync("OK lab");
		}, 0);
	}

	[Fact]
	public async Task IncompleteBestEffortMultiRunReplyTimesOut()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			using var connection = new TcpClient();
			await connection.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
			using var server = await listener.AcceptTcpClientAsync();
			using var reader = new StreamReader(server.GetStream(), leaveOpen: true);
			using var writer = new StreamWriter(server.GetStream(), leaveOpen: true) { AutoFlush = true };
			await writer.WriteLineAsync("* lab ready");
			using var client = new ScriptClient(connection.GetStream(), partialFailureTimeout: TimeSpan.FromMilliseconds(100));
			var command = Task.Run(() => client.Transact("run device=(one,two)"));
			Assert.Equal("run device=(one,two)", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			await writer.WriteLineAsync("ERR device=one code=unknown-device not found");
			await Assert.ThrowsAsync<IOException>(async () => await command.WaitAsync(TimeSpan.FromSeconds(5)));
		}
		finally
		{
			listener.Stop();
		}
	}

	[Fact]
	public void SynchronousGreetingReportsPrecedingFeedbackWithoutReadingAhead()
	{
		var content = "* starting\n* lab ready tool=Lab version=1 instance=test home=home port=1\n* later\n";
		using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
		var feedback = new List<string>();
		var greeting = ScriptRunner.ReadConsoleGreeting(stream, feedback.Add);
		Assert.Equal(new[] { "* starting" }, feedback);
		Assert.Contains("instance=test", greeting);
		using var reader = new StreamReader(stream);
		Assert.Equal("* later", reader.ReadLine());
	}

	[Fact]
	public async Task EmptyDeviceListFailsWithoutSendingACommand()
	{
		await RunScript("run device=()\n", async (reader, writer) =>
		{
			Assert.Null(await reader.ReadLineAsync());
		}, 2);
	}

	[Fact]
	public async Task AsyncGreetingReportsFeedbackAndHonorsWholeHandshakeDeadline()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			using var connection = new TcpClient();
			await connection.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
			using var server = await listener.AcceptTcpClientAsync();
			using var writer = new StreamWriter(server.GetStream(), leaveOpen: true) { AutoFlush = true };
			await writer.WriteLineAsync("* starting");
			await writer.WriteLineAsync("* lab ready tool=Lab version=1 instance=test home=home port=1");
			var feedback = new List<string>();
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
			var greeting = await ScriptRunner.ReadConsoleGreetingAsync(connection.GetStream(), timeout.Token, feedback.Add);
			Assert.Equal(new[] { "* starting" }, feedback);
			Assert.Contains("instance=test", greeting);

			using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
			var read = ScriptRunner.ReadConsoleGreetingAsync(connection.GetStream(), deadline.Token);
			var trickle = Task.Run(async () =>
			{
				for (var i = 0; i < 12; i++)
				{
					await writer.WriteAsync("*");
					await Task.Delay(20);
				}
			});
			await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await read.WaitAsync(TimeSpan.FromSeconds(5)));
			await trickle;
		}
		finally
		{
			listener.Stop();
		}
	}

	[Fact]
	public async Task UnexpectedOutputFailureFromPumpPropagates()
	{
		var path = Path.Combine(Directory.GetCurrentDirectory(), "console-failure-" + Guid.NewGuid().ToString("N") + ".txt");
		await File.WriteAllTextAsync(path, "show lab\n");
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			using var connection = new TcpClient();
			await connection.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
			using var server = await listener.AcceptTcpClientAsync();
			using var reader = new StreamReader(server.GetStream(), leaveOpen: true);
			using var writer = new StreamWriter(server.GetStream(), leaveOpen: true) { AutoFlush = true };
			await writer.WriteLineAsync("* lab ready tool=Lab version=1 instance=test home=home port=1");
			using var output = new FailingOutput();
			var run = Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path, null, output));
			Assert.Equal("show lab", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			await writer.WriteLineAsync("* trigger");
			var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await run.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal("output failed", error.Message);
		}
		finally
		{
			listener.Stop();
			File.Delete(path);
		}
	}

	private sealed class FailingOutput : StringWriter
	{
		public override void WriteLine(string value)
		{
			if (value == "* trigger")
				throw new InvalidOperationException("output failed");

			base.WriteLine(value);
		}
	}

	[Fact]
	public async Task GreetingCanBeReadBeforeScriptWithoutLosingProtocolBytes()
	{
		var path = Path.Combine(Directory.GetCurrentDirectory(), "console-handshake-" + Guid.NewGuid().ToString("N") + ".txt");
		await File.WriteAllTextAsync(path, "show lab\n");
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			using var client = new TcpClient();
			await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
			using var server = await listener.AcceptTcpClientAsync();
			using var writer = new StreamWriter(server.GetStream()) { AutoFlush = true };
			using var reader = new StreamReader(server.GetStream(), leaveOpen: true);
			var stream = client.GetStream();
			stream.ReadTimeout = 100;
			Assert.Throws<IOException>(() => ScriptRunner.ReadConsoleGreeting(stream));
			await writer.WriteLineAsync("* lab ready tool=Lab version=1 instance=test home=home port=1");
			var greeting = ScriptRunner.ReadConsoleGreeting(stream);
			stream.ReadTimeout = Timeout.Infinite;
			using var output = new StringWriter();
			var run = Task.Run(() => ScriptRunner.RunConsole(stream, path, null, output, greeting));
			Assert.Equal("show lab", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			await writer.WriteLineAsync("OK lab");
			Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Contains("* lab ready", output.ToString());
		}
		finally
		{
			listener.Stop();
			File.Delete(path);
		}
	}

	[Fact]
	public async Task ServiceClockCommandSupportsConsoleDateAndTime()
	{
		var root = Path.Combine(Directory.GetCurrentDirectory(), "console-clock-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var path = Path.Combine(root, "setup.script");
			await File.WriteAllTextAsync(path, "register name=vm kind=virtual-qemu platform=x86\nboot-options device=vm date=@date time=@time\n");
			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, true));
			using var connection = new TcpClient("127.0.0.1", host.BoundPort);
			using var output = new StringWriter();
			var result = await Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path, null, output)).WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(0, result);
			Assert.Matches(@"date=\d{4}-\d{2}-\d{2} time=\d{2}-\d{2}-\d{2}", host.Devices.Find("vm").BootOptions);
			Assert.Contains("OK local-time=", output.ToString());
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public async Task ConsoleRunsAgainstRealHostAndLeavesServiceRunning()
	{
		var root = Path.Combine(Directory.GetCurrentDirectory(), "console-host-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var path = Path.Combine(root, "setup.script");
			await File.WriteAllTextAsync(path, "register name=@name mac=@random-mac kind=virtual-qemu platform=x86\nexit\n");
			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, true));
			using var connection = new TcpClient("127.0.0.1", host.BoundPort);
			using var output = new StringWriter();
			var result = await Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path,
				new Dictionary<string, string> { ["name"] = "vm" }, output)).WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(0, result);
			Assert.NotNull(host.Devices.Find("vm"));
			Assert.False(host.Completion.IsCompleted);
			Assert.Contains("registered", output.ToString());
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public async Task BestEffortMultiRunDrainsRealDispatcherErrors()
	{
		var root = Path.Combine(Directory.GetCurrentDirectory(), "console-multirun-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var path = Path.Combine(root, "setup.script");
			await File.WriteAllTextAsync(path, "?run device=(missing1,missing2)\nregister name=vm kind=virtual-qemu platform=x86\n");
			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, true));
			using var connection = new TcpClient("127.0.0.1", host.BoundPort);
			using var output = new StringWriter();
			var result = await Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path, null, output)).WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(0, result);
			Assert.NotNull(host.Devices.Find("vm"));
			Assert.Contains("ERR device=missing1 code=unknown-device", output.ToString());
			Assert.Contains("ERR device=missing2 code=unknown-device", output.ToString());
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void RemoteVariableMacAvoidsRegisteredAndPreviouslyGeneratedValues()
	{
		var suffixes = new Queue<int>(new[] { 1, 2, 2, 3 });
		var variables = new ScriptVariables("home", "id", "4101", "script", null,
			mac => mac == "52-54-00-00-00-01", () => suffixes.Dequeue());
		Assert.Equal("52-54-00-00-00-02", variables.Expand("@random-mac"));
		Assert.Equal("52-54-00-00-00-03", variables.Expand("@random-mac"));
	}

	private static async Task RunScript(string script, Func<StreamReader, StreamWriter, Task> server, int expected, Action<string> check = null)
	{
		var path = Path.Combine(Directory.GetCurrentDirectory(), "console-script-" + Guid.NewGuid().ToString("N") + ".txt");
		await File.WriteAllTextAsync(path, script);
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			using var connection = new TcpClient();
			await connection.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
			using var accepted = await listener.AcceptTcpClientAsync();
			using var serverStream = accepted.GetStream();
			using var reader = new StreamReader(serverStream, leaveOpen: true);
			using var writer = new StreamWriter(serverStream, leaveOpen: true) { AutoFlush = true };
			using var output = new StringWriter();
			await writer.WriteLineAsync("* lab ready tool=Lab version=1 instance=id-123 home=\"C:\\\\lab home\" port=4101");
			var serverTask = Task.Run(async () =>
			{
				try
				{
					await server(reader, writer);
				}
				catch
				{
					accepted.Dispose();
					throw;
				}
			});
			var clientTask = Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path,
				new Dictionary<string, string> { ["name"] = "passed" }, output));
			Assert.Equal(expected, await clientTask.WaitAsync(TimeSpan.FromSeconds(10)));
			await serverTask.WaitAsync(TimeSpan.FromSeconds(10));
			check?.Invoke(output.ToString());
		}
		finally
		{
			listener.Stop();
			File.Delete(path);
		}
	}
}
