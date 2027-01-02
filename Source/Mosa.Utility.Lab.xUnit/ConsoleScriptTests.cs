// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class ConsoleScriptTests : IDisposable
{
	private readonly SocketTestSession session;

	public ConsoleScriptTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public async Task ConsoleUsesGreetingVariablesAndDisplaysTraffic()
	{
		await RunScript("@name=default\n@mac=@random-mac\nshow @home @instance @port @name @sequence @mac\n", async (reader, writer) =>
		{
			Assert.Equal("list devices", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "# device=old mac=52-54-00-ff-ff-ff kind=virtual-qemu");
			await session.WriteLineAsync(writer, "OK devices=1");
			var command = await session.ReadLineAsync(reader);
			Assert.StartsWith(@"show C:\lab home id-123 4101 passed 1 52-54-00-", command);
			await session.WriteLineAsync(writer, "* device=vm stage=boot");
			await session.WriteLineAsync(writer, "--- data kind=serial bytes=5");
			await session.RunAsync("serial data send", token => writer.WriteAsync("hello\n--- end data\n".AsMemory(), token));
			await session.WriteLineAsync(writer, "OK done");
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
				Assert.Equal("clock", await session.ReadLineAsync(reader));
				await session.WriteLineAsync(writer, "OK local-time=" + value);
			}

			Assert.Equal("show 2001-12-31 00-00-01 03-00-00 1999-12-30", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "OK done");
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
			Assert.Equal("clock", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, response);
			Assert.Null(await session.ReadLineAsync(reader));
		}, 2, output => Assert.Contains("local clock", output));
	}

	[Fact]
	public async Task VerdictsBeforeAndBetweenRepliesAreNotCommandResponses()
	{
		await RunScript("run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "ERR run-failed device=one run=1 result=FAIL stage=boot");
			await session.WriteLineAsync(writer, "OK device=one run=1 started");
			await session.WriteLineAsync(writer, "OK device=two run=2 started");
			Assert.Equal("show lab", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "OK device=two run=2 result=PASS duration=1");
			await session.WriteLineAsync(writer, "OK lab");
		}, 1, output => Assert.Contains("result=FAIL", output));
	}

	[Theory]
	[InlineData("quit")]
	[InlineData("exit")]
	public async Task LocalExitDoesNotWaitOrSendExit(string exit)
	{
		await RunScript($"run device=one\n{exit}\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=one", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "OK device=one run=7 started");
			Assert.Null(await session.ReadLineAsync(reader));
		}, 0);
	}

	[Fact]
	public async Task LocalExitReportsAnAlreadyReceivedFailure()
	{
		await RunScript("run device=one\nexit\n", async (reader, writer) =>
		{
			Assert.Equal("run device=one", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "ERR run-failed device=one run=7 result=FAIL stage=boot");
			await session.WriteLineAsync(writer, "OK device=one run=7 started");
			Assert.Null(await session.ReadLineAsync(reader));
		}, 1);
	}

	[Fact]
	public async Task BestEffortAndErrorsUseScriptExitCodes()
	{
		await RunScript("?unknown\nshow @missing\n", async (reader, writer) =>
		{
			Assert.Equal("unknown", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "ERR unknown-command unknown");
			Assert.Null(await session.ReadLineAsync(reader));
		}, 2, output => Assert.Contains("@missing", output));
	}

	[Fact]
	public async Task PartialMultiRunErrorStopsScriptAfterAllIssuanceReplies()
	{
		await RunScript("run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "OK device=one run=1 started");
			await session.WriteLineAsync(writer, "ERR device=two code=device-busy busy");
			Assert.Null(await session.ReadLineAsync(reader));
		}, 2);
	}

	[Fact]
	public async Task MultiRunStopsImmediatelyOnFirstDeviceError()
	{
		await RunScript("run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "ERR device=one code=unknown-device not found");
			Assert.Null(await session.ReadLineAsync(reader));
		}, 2);
	}

	[Fact]
	public async Task BestEffortMultiRunDrainsAllDeviceReplies()
	{
		await RunScript("?run device=(one,two)\nshow lab\n", async (reader, writer) =>
		{
			Assert.Equal("run device=(one,two)", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "ERR device=one code=unknown-device not found");
			await session.WriteLineAsync(writer, "ERR device=two code=device-busy busy");
			Assert.Equal("show lab", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "OK lab");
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
			await session.ConnectAsync(connection, (IPEndPoint)listener.LocalEndpoint);
			using var server = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			using var reader = new StreamReader(server.GetStream(), leaveOpen: true);
			using var writer = new StreamWriter(server.GetStream(), leaveOpen: true) { AutoFlush = true };
			await session.WriteLineAsync(writer, "* lab ready");
			using var client = new ScriptClient(connection.GetStream(), partialFailureTimeout: TimeSpan.FromMilliseconds(100));
			var command = Task.Run(() => client.Transact("run device=(one,two)"));
			Assert.Equal("run device=(one,two)", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "ERR device=one code=unknown-device not found");
			await Assert.ThrowsAsync<IOException>(async () => await session.RunAsync("partial failure", token => command.WaitAsync(token)));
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
			Assert.Null(await session.ReadLineAsync(reader));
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
			await session.ConnectAsync(connection, (IPEndPoint)listener.LocalEndpoint);
			using var server = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			using var writer = new StreamWriter(server.GetStream(), leaveOpen: true) { AutoFlush = true };
			await session.WriteLineAsync(writer, "* starting");
			await session.WriteLineAsync(writer, "* lab ready tool=Lab version=1 instance=test home=home port=1");
			var feedback = new List<string>();
			var greeting = await session.RunAsync("console greeting", token => ScriptRunner.ReadConsoleGreetingAsync(connection.GetStream(), token, feedback.Add));
			Assert.Equal(new[] { "* starting" }, feedback);
			Assert.Contains("instance=test", greeting);

			using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
			var read = ScriptRunner.ReadConsoleGreetingAsync(connection.GetStream(), deadline.Token);
			var trickle = Task.Run(async () =>
			{
				for (var i = 0; i < 12; i++)
				{
					await session.RunAsync("greeting trickle", token => writer.WriteAsync("*".AsMemory(), token));
					await Task.Delay(20);
				}
			});
			await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await session.RunAsync("greeting deadline", token => read.WaitAsync(token)));
			await session.RunAsync("greeting trickle completion", token => trickle.WaitAsync(token));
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
			await session.ConnectAsync(connection, (IPEndPoint)listener.LocalEndpoint);
			using var server = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			using var reader = new StreamReader(server.GetStream(), leaveOpen: true);
			using var writer = new StreamWriter(server.GetStream(), leaveOpen: true) { AutoFlush = true };
			await session.WriteLineAsync(writer, "* lab ready tool=Lab version=1 instance=test home=home port=1");
			using var output = new FailingOutput();
			var run = Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path, null, output));
			Assert.Equal("show lab", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "* trigger");
			var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await session.RunAsync("console failure", token => run.WaitAsync(token)));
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
			await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
			using var server = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			using var writer = new StreamWriter(server.GetStream()) { AutoFlush = true };
			using var reader = new StreamReader(server.GetStream(), leaveOpen: true);
			var stream = client.GetStream();
			stream.ReadTimeout = 100;
			Assert.Throws<IOException>(() => ScriptRunner.ReadConsoleGreeting(stream));
			await session.WriteLineAsync(writer, "* lab ready tool=Lab version=1 instance=test home=home port=1");
			var greeting = ScriptRunner.ReadConsoleGreeting(stream);
			stream.ReadTimeout = Timeout.Infinite;
			using var output = new StringWriter();
			var run = Task.Run(() => ScriptRunner.RunConsole(stream, path, null, output, greeting));
			Assert.Equal("show lab", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, "OK lab");
			Assert.Equal(0, await session.RunAsync("run completion", token => run.WaitAsync(token)));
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
			using var connection = new TcpClient();
			await session.ConnectLabAsync(connection, host.BoundPort);
			using var output = new StringWriter();
			var result = await session.RunAsync("console script", token => Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path, null, output), token).WaitAsync(token));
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
			using var connection = new TcpClient();
			await session.ConnectLabAsync(connection, host.BoundPort);
			using var output = new StringWriter();
			var result = await session.RunAsync("console script", token => Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path,
				new Dictionary<string, string> { ["name"] = "vm" }, output), token).WaitAsync(token));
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
			using var connection = new TcpClient();
			await session.ConnectLabAsync(connection, host.BoundPort);
			using var output = new StringWriter();
			var result = await session.RunAsync("console script", token => Task.Run(() => ScriptRunner.RunConsole(connection.GetStream(), path, null, output), token).WaitAsync(token));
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

	private async Task RunScript(string script, Func<StreamReader, StreamWriter, Task> server, int expected, Action<string> check = null)
	{
		var path = Path.Combine(Directory.GetCurrentDirectory(), "console-script-" + Guid.NewGuid().ToString("N") + ".txt");
		await File.WriteAllTextAsync(path, script);
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			using var connection = new TcpClient();
			await session.ConnectAsync(connection, (IPEndPoint)listener.LocalEndpoint);
			using var accepted = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			using var serverStream = accepted.GetStream();
			using var reader = new StreamReader(serverStream, leaveOpen: true);
			using var writer = new StreamWriter(serverStream, leaveOpen: true) { AutoFlush = true };
			using var output = new StringWriter();
			await session.WriteLineAsync(writer, "* lab ready tool=Lab version=1 instance=id-123 home=\"C:\\\\lab home\" port=4101");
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
			Assert.Equal(expected, await session.RunAsync("clientTask completion", token => clientTask.WaitAsync(token)));
			await session.RunAsync("serverTask completion", token => serverTask.WaitAsync(token));
			check?.Invoke(output.ToString());
		}
		finally
		{
			listener.Stop();
			File.Delete(path);
		}
	}
}
