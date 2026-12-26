// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class QemuBootMonitorTests
{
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
		using var client = new TcpClient { ReceiveTimeout = 5000, SendTimeout = 5000 };
		client.Connect("127.0.0.1", port);
		using var stream = client.GetStream();
		using var reader = new StreamReader(stream);
		using var writer = new StreamWriter(stream) { AutoFlush = true };
		writer.WriteLine("{\"QMP\":{}}");
		using var finalResponseWritten = new ManualResetEventSlim();
		var messages = new List<string>();
		var report = Task.Factory.StartNew(() => MonitorType.GetMethod("Report").Invoke(monitor, [(OutputStatusDelegate)(message =>
		{
			messages.Add(message);
			var isFinalResponse = (!hasVgaConsole && message == "  EIP=00501234") || (hasVgaConsole && message == "  Boot");
			if (isFinalResponse && !finalResponseWritten.Wait(TimeSpan.FromSeconds(5)))
				throw new TimeoutException("Timed out waiting for the final QMP response to be written");
		})]), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		var commands = new List<string>();
		var monitorCommands = new List<string>();
		var responses = new object[] { new { }, new { status = "running" }, "EIP=00501234", "00000000000b8000: 0x0742 0x076f 0x076f 0x0774" };
		for (var index = 0; index < (hasVgaConsole ? 4 : 3); index++)
		{
			var response = responses[index];
			var command = reader.ReadLine();
			using var json = JsonDocument.Parse(command);
			commands.Add(json.RootElement.GetProperty("execute").GetString());
			if (json.RootElement.GetProperty("arguments").TryGetProperty("command-line", out var monitorCommand))
				monitorCommands.Add(monitorCommand.GetString());
			writer.WriteLine("{\"event\":\"RESUME\"}");
			writer.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object> { ["return"] = response }));
			if (index == (hasVgaConsole ? 3 : 2))
				finalResponseWritten.Set();
		}
		await report.WaitAsync(TimeSpan.FromSeconds(5));

		Assert.Equal(new[] { "qmp_capabilities", "query-status", "human-monitor-command", "human-monitor-command" }.Take(hasVgaConsole ? 4 : 3), commands);
		Assert.Equal(new[] { "info registers", "xp /2000xh 0xb8000" }.Take(hasVgaConsole ? 2 : 1), monitorCommands);
		Assert.Contains("  EIP=00501234", messages);
		Assert.Contains(messages, message => message.Contains("running"));
		if (hasVgaConsole)
			Assert.Contains("  Boot", messages);
		else
			Assert.DoesNotContain("QEMU VGA console:", messages);
	}

	[Fact]
	public void MissingMonitorConnectionReportsAnError()
	{
		using var monitor = (IDisposable)Activator.CreateInstance(MonitorType);
		var messages = new List<string>();

		MonitorType.GetMethod("Report").Invoke(monitor, [(OutputStatusDelegate)messages.Add]);

		Assert.Equal("ERROR: QEMU boot monitor did not connect.", Assert.Single(messages));
	}
}
