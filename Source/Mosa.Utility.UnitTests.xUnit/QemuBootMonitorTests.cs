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

	[Fact]
	public async Task MonitorReportsStatusRegistersAndConsoleWithInterleavedEvents()
	{
		using var monitor = (IDisposable)Activator.CreateInstance(MonitorType);
		var startInfo = new ProcessStartInfo { Arguments = "-snapshot" };
		MonitorType.GetMethod("Configure").Invoke(monitor, [startInfo]);
		Assert.StartsWith("-snapshot -qmp tcp:127.0.0.1:", startInfo.Arguments);
		var port = int.Parse(startInfo.Arguments[(startInfo.Arguments.LastIndexOf(':') + 1)..]);
		using var client = new TcpClient();
		await client.ConnectAsync("127.0.0.1", port);
		using var stream = client.GetStream();
		using var reader = new StreamReader(stream);
		using var writer = new StreamWriter(stream) { AutoFlush = true };
		await writer.WriteLineAsync("{\"QMP\":{}}");
		var messages = new List<string>();
		var report = Task.Run(() => MonitorType.GetMethod("Report").Invoke(monitor, [(OutputStatusDelegate)messages.Add]));
		var commands = new List<string>();
		var monitorCommands = new List<string>();
		foreach (var response in new object[] { new { }, new { status = "running" }, "EIP=00501234", "00000000000b8000: 0x0742 0x076f 0x076f 0x0774" })
		{
			var command = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
			using var json = JsonDocument.Parse(command);
			commands.Add(json.RootElement.GetProperty("execute").GetString());
			if (json.RootElement.GetProperty("arguments").TryGetProperty("command-line", out var monitorCommand))
				monitorCommands.Add(monitorCommand.GetString());
			await writer.WriteLineAsync("{\"event\":\"RESUME\"}");
			await writer.WriteLineAsync(JsonSerializer.Serialize(new Dictionary<string, object> { ["return"] = response }));
		}
		await report.WaitAsync(TimeSpan.FromSeconds(5));

		Assert.Equal(new[] { "qmp_capabilities", "query-status", "human-monitor-command", "human-monitor-command" }, commands);
		Assert.Equal(new[] { "info registers", "xp /2000xh 0xb8000" }, monitorCommands);
		Assert.Contains("  EIP=00501234", messages);
		Assert.Contains(messages, message => message.Contains("running"));
		Assert.Contains("  Boot", messages);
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
