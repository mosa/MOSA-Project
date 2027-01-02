// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Mosa.TestSupport;
using Mosa.Utility.UnitTests;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.UnitTests.xUnit;

public class QemuBootMonitorTests
{
	private readonly ITestOutputHelper output;

	public QemuBootMonitorTests(ITestOutputHelper output) => this.output = output;

	private static readonly Type MonitorType = typeof(UnitTestEngine).Assembly.GetType("Mosa.Utility.UnitTests.QemuBootMonitor", throwOnError: true);

	[Fact]
	public void VgaDecoderDiscardsAddressesAndAttributesAndPreservesRows()
	{
		var firstRow = "Initializing kernel...".PadRight(80);
		var secondRow = "> Page table...".PadRight(80);
		var memory = "00000000000b8000: " + string.Join(" ", firstRow.Select(c => $"0x{(0x0700 | c):x4}"))
			+ "\n00000000000b80a0: " + string.Join(" ", secondRow.Select(c => $"0x{(0x0E00 | c):x4}"));
		var lines = (IEnumerable<string>)MonitorType.GetMethod("DecodeVgaConsole", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, [memory]);

		Assert.Equal(new[] { "Initializing kernel...", "> Page table..." }, lines);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task MonitorReportsStatusRegistersAndConsoleWithInterleavedEvents(bool hasVgaConsole)
	{
		using var monitor = (IDisposable)Activator.CreateInstance(MonitorType, [hasVgaConsole]);
		var startInfo = new ProcessStartInfo { Arguments = "-snapshot" };
		MonitorType.GetMethod("Configure").Invoke(monitor, [startInfo]);
		Assert.StartsWith("-snapshot -qmp tcp:127.0.0.1:", startInfo.Arguments);
		var port = int.Parse(startInfo.Arguments[(startInfo.Arguments.LastIndexOf(':') + 1)..]);
		await using var session = new SocketTestSession(output.WriteLine);
		using var client = new TcpClient();
		await session.ConnectAsync(client, new IPEndPoint(IPAddress.Loopback, port));
		session.Log($"[Test] QMP client connected to {client.Client.RemoteEndPoint}.");
		using var stream = client.GetStream();
		using var reader = new StreamReader(stream);
		using var writer = new StreamWriter(stream) { AutoFlush = true };
		await WriteLine(session, writer, "{\"QMP\":{}}");
		var finalResponseWritten = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var messages = new List<string>();
		var report = Task.Factory.StartNew(() => MonitorType.GetMethod("Report").Invoke(monitor, [(OutputStatusDelegate)(message =>
		{
			messages.Add(message);
			var isFinalResponse = (!hasVgaConsole && message == "  EIP=00501234") || (hasVgaConsole && message == "  Boot");
			if (isFinalResponse)
				session.RunAsync("final QMP response write", token => finalResponseWritten.Task.WaitAsync(token)).GetAwaiter().GetResult();
		})]), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		var commands = new List<string>();
		var monitorCommands = new List<string>();
		var responses = new object[] { new { }, new { status = "running" }, "EIP=00501234", "00000000000b8000: 0x0742 0x076f 0x076f 0x0774" };
		for (var index = 0; index < (hasVgaConsole ? 4 : 3); index++)
		{
			var response = responses[index];
			var command = await session.ReadLineAsync(reader);
			using var json = JsonDocument.Parse(command);
			commands.Add(json.RootElement.GetProperty("execute").GetString());
			if (json.RootElement.GetProperty("arguments").TryGetProperty("command-line", out var monitorCommand))
				monitorCommands.Add(monitorCommand.GetString());
			await WriteLine(session, writer, "{\"event\":\"RESUME\"}");
			await WriteLine(session, writer, JsonSerializer.Serialize(new Dictionary<string, object> { ["return"] = response }));
			if (index == (hasVgaConsole ? 3 : 2))
				finalResponseWritten.SetResult();
		}
		await session.RunAsync("monitor report", token => report.WaitAsync(token));

		Assert.Equal(new[] { "qmp_capabilities", "query-status", "human-monitor-command", "human-monitor-command" }.Take(hasVgaConsole ? 4 : 3), commands);
		Assert.Equal(new[] { "info registers", "xp /2000xh 0xb8000" }.Take(hasVgaConsole ? 2 : 1), monitorCommands);
		Assert.Contains("  EIP=00501234", messages);
		Assert.Contains(messages, message => message.Contains("running"));
		if (hasVgaConsole)
			Assert.Contains("  Boot", messages);
		else
			Assert.DoesNotContain("QEMU VGA console:", messages);
	}

	private static Task WriteLine(SocketTestSession session, StreamWriter writer, string line)
		=> session.RunAsync("QMP send", token => writer.WriteLineAsync(line.AsMemory(), token));

	[Fact]
	public void MissingMonitorConnectionReportsAnError()
	{
		using var monitor = (IDisposable)Activator.CreateInstance(MonitorType);
		var messages = new List<string>();

		MonitorType.GetMethod("Report").Invoke(monitor, [(OutputStatusDelegate)messages.Add]);

		Assert.Equal("ERROR: QEMU boot monitor did not connect.", Assert.Single(messages));
	}
}
