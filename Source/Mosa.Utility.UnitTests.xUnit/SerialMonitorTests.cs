// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.HardwareDebugger;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class SerialMonitorTests
{
	[Fact]
	public void InteractiveHelpListsAllEnabledCommands()
	{
		var messages = new List<string>();

		SerialMonitor.WriteCommandHelp(messages.Add, true, true, true, true, true, true);

		Assert.Equal(6, messages.Count);
		Assert.Equal("[SERIAL] Commands: ? help; R reboot; S guest shutdown; I arm idle shutdown; C cancel timers; Ctrl+C stop.", messages[0]);
		Assert.StartsWith("[SERIAL] P:", messages[1]);
		Assert.StartsWith("[SERIAL] W:", messages[2]);
		Assert.StartsWith("[SERIAL] A:", messages[3]);
		Assert.StartsWith("[SERIAL] N:", messages[4]);
		Assert.StartsWith("[SERIAL] O:", messages[5]);
	}

	[Fact]
	public void HelpOmitsCommandsNotAvailableToSerialMonitor()
	{
		var messages = new List<string>();

		SerialMonitor.WriteCommandHelp(messages.Add, true, false, false, false, false, false);

		Assert.Contains("? help", Assert.Single(messages));
		messages.Clear();
		SerialMonitor.WriteCommandHelp(messages.Add, false, true, true, true, true, true);
		Assert.Equal("[SERIAL] Press Ctrl+C to stop.", Assert.Single(messages));
	}

	[Theory]
	[InlineData("M1 I bench completed result=pass", true)]
	[InlineData("M1 I bench completed result=fail", false)]
	[InlineData("M1 W bench skipped reason=performance_timer_unavailable", false)]
	[InlineData("M1 E bench completed result=pass", false)]
	[InlineData("M1 I bench completed", false)]
	[InlineData("M1 I bench completed result=pass garbage", false)]
	[InlineData("M1 I bench completed result=pass result=fail", false)]
	public void BenchmarkPassRequiresValidStructuredSuccess(string line, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsBenchmarkPass(line));
	}

	[Theory]
	[InlineData("M1 I nova shutdown.accepted", true)]
	[InlineData("M1 E nova shutdown.accepted", false)]
	[InlineData("M1 I nova shutdown.failed", false)]
	[InlineData("prefix M1 I nova shutdown.accepted", false)]
	[InlineData("M1 I nova shutdown.accepted garbage", false)]
	public void ShutdownAcknowledgementRequiresExactValidRecord(string line, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsShutdownAcknowledged(line));
	}

	[Theory]
	[InlineData('c', true)]
	[InlineData('s', true)]
	[InlineData('w', true)]
	[InlineData('a', true)]
	[InlineData('n', true)]
	[InlineData('o', true)]
	[InlineData('r', false)]
	[InlineData('p', false)]
	[InlineData('?', false)]
	[InlineData('\0', false)]
	[InlineData(null, false)]
	public void ExplicitCancelShutdownOrWakeDisarmsRecovery(char? command, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.CancelsRecovery(command));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ManualPowerInvokesExactlyOneActionWithProvidedToken(bool turnOn)
	{
		using var cancellation = new CancellationTokenSource();
		var calls = 0;
		var messages = new List<string>();

		await SerialMonitor.ExecuteManualPowerAsync(turnOn, token =>
		{
			Assert.Equal(cancellation.Token, token);
			calls++;
			return Task.CompletedTask;
		}, messages.Add, cancellation.Token);

		Assert.Equal(1, calls);
		Assert.Single(messages);
		Assert.Contains(turnOn ? "power on requested" : "power off requested", messages[0]);
		Assert.Contains("recovery are disabled", messages[0]);
		if (!turnOn)
			Assert.Contains("Wake-on-LAN requires restoring external power", messages[0]);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task UnavailableManualPowerReportsWithoutAction(bool turnOn)
	{
		var messages = new List<string>();

		await SerialMonitor.ExecuteManualPowerAsync(turnOn, null, messages.Add, CancellationToken.None);

		Assert.Equal("[POWER] External power control is available in remote-debug only.", Assert.Single(messages));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ManualPowerFailureIsNotSwallowedOrRetried(bool turnOn)
	{
		var calls = 0;
		var failure = new InvalidOperationException("Power request failed.");

		var observed = await Assert.ThrowsAsync<InvalidOperationException>(() => SerialMonitor.ExecuteManualPowerAsync(turnOn, _ =>
		{
			calls++;
			return Task.FromException(failure);
		}, _ => { }, CancellationToken.None));

		Assert.Same(failure, observed);
		Assert.Equal(1, calls);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CancelledManualPowerDoesNotInvokeAction(bool turnOn)
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		var calls = 0;

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SerialMonitor.ExecuteManualPowerAsync(turnOn, _ =>
		{
			calls++;
			return Task.CompletedTask;
		}, _ => { }, cancellation.Token));

		Assert.Equal(0, calls);
	}

	[Theory]
	[InlineData(599999, false)]
	[InlineData(600000, true)]
	[InlineData(600001, true)]
	public void DebugIdleShutdownRequiresTenMinutesSinceHeartbeat(int milliseconds, bool expected)
	{
		var heartbeat = TimeSpan.FromMinutes(5);

		Assert.Equal(expected, SerialMonitor.IsDebugSessionIdle(heartbeat, heartbeat + TimeSpan.FromMilliseconds(milliseconds)));
		Assert.False(SerialMonitor.IsDebugSessionIdle(null, TimeSpan.FromDays(1)));
		Assert.False(SerialMonitor.IsDebugSessionIdle(heartbeat + TimeSpan.FromMinutes(10), heartbeat + TimeSpan.FromMinutes(10)));
	}

	[Theory]
	[InlineData(@"\x1B[92m> PC Service...\x1B[90m [Completed]", "> PC Service... [Completed]")]
	[InlineData(@"\x1B[0;92mReady\x1B[m", "Ready")]
	[InlineData("M1 I bench clock hz=3579545 mask=16777215", "M1 I bench clock hz=3579545 mask=16777215")]
	[InlineData(@"bad \x00 \xFF \x1B[92", @"bad \x00 \xFF \x1B[92")]
	[InlineData(@"\x1B[2J", @"\x1B[2J")]
	public void ConsoleColorsAreRemovedWithoutHidingOtherUnexpectedBytes(string line, string expected)
	{
		Assert.Equal(expected, SerialMonitor.StripConsoleColors(line));
	}

	[Fact]
	public void FirstDataPreviewEscapesControlBytesAndDelimiters()
	{
		byte[] data = [0x00, 0x0A, 0x0D, 0x09, 0x1B, 0xFF, (byte)'A', (byte)'\\', (byte)'"'];

		Assert.Equal("Hex: 00 0A 0D 09 1B FF 41 5C 22; ASCII: \"\\x00\\n\\r\\t\\x1B\\xFFA\\\\\\\"\"", SerialMonitor.FormatFirstDataPreview(data));
	}

	[Theory]
	[InlineData("", "Hex: ; ASCII: \"\"")]
	[InlineData("A", "Hex: 41; ASCII: \"A\"")]
	[InlineData("1234567890", "Hex: 31 32 33 34 35 36 37 38 39 30; ASCII: \"1234567890\"")]
	[InlineData("12345678901", "Hex: 31 32 33 34 35 36 37 38 39 30 ...; ASCII: \"1234567890...\"")]
	public void FirstDataPreviewLimitsOutputToTenBytes(string input, string expected)
	{
		Assert.Equal(expected, SerialMonitor.FormatFirstDataPreview(System.Text.Encoding.ASCII.GetBytes(input)));
	}

	[Theory]
	[InlineData(60000, 0, false)]
	[InlineData(60000, 29999, false)]
	[InlineData(29999, 60000, false)]
	[InlineData(30000, 30000, true)]
	[InlineData(60000, 60000, true)]
	public void PowerQuietRequiresBothSerialAndNetworkSilence(int serialMilliseconds, int networkMilliseconds, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsPowerQuiet(TimeSpan.FromMilliseconds(serialMilliseconds), TimeSpan.FromMilliseconds(networkMilliseconds)));
	}

	[Fact]
	public void WaitingStatusOmitsUnknownFieldsAndDoesNotChangeWithUptime()
	{
		var first = SerialMonitor.GetStatus("COM3", TimeSpan.Zero, 0, 0, null, null, false, false, null);
		var later = SerialMonitor.GetStatus("COM3", TimeSpan.FromMinutes(5), 0, 0, null, null, false, false, null);

		Assert.Equal("[STATUS] COM3: waiting for serial data", first);
		Assert.Equal(first, later);
	}

	[Fact]
	public void KnownInventoryAppearsWithoutRepeatingSerialLines()
	{
		var status = SerialMonitor.GetStatus("COM3", TimeSpan.FromSeconds(2), 3, 4, 5, 2UL * 1024 * 1024 * 1024, false, false, TimeSpan.FromSeconds(1));

		Assert.Contains("COM3: receiving", status);
		Assert.Contains("GiB available", status);
		Assert.Contains("map 4/5", status);
		Assert.Contains("PCI 3", status);
		Assert.DoesNotContain("latest", status);
		Assert.True(status.Length < 100);
	}

	[Fact]
	public void FailMarkerTakesPrecedenceOverPassMarker()
	{
		var status = SerialMonitor.GetStatus("COM3", TimeSpan.Zero, 0, 0, null, null, true, true, TimeSpan.Zero);

		Assert.Equal("[STATUS] COM3: FAIL", status);
	}

	[Theory]
	[InlineData(29999, false)]
	[InlineData(30000, true)]
	[InlineData(30001, true)]
	public void RebootTimeoutUsesThirtySecondsSinceRequest(int milliseconds, bool expected)
	{
		var sent = TimeSpan.FromSeconds(120);

		Assert.Equal(expected, SerialMonitor.IsRebootTimedOut(sent, sent + TimeSpan.FromMilliseconds(milliseconds)));
	}

	[Fact]
	public void NoPendingRebootNeverTriggersPowerRecovery()
	{
		Assert.False(SerialMonitor.IsRebootTimedOut(null, TimeSpan.FromDays(1)));
		Assert.False(SerialMonitor.IsRebootAcknowledgementTimedOut(null, TimeSpan.FromDays(1), false));
	}

	[Theory]
	[InlineData(1999, false, false)]
	[InlineData(2000, false, true)]
	[InlineData(2001, false, true)]
	[InlineData(2000, true, false)]
	[InlineData(60000, true, false)]
	public void UnacknowledgedRestartFallsBackAfterTwoSeconds(int milliseconds, bool acknowledged, bool expected)
	{
		var sent = TimeSpan.FromSeconds(120);

		Assert.Equal(expected, SerialMonitor.IsRebootAcknowledgementTimedOut(sent, sent + TimeSpan.FromMilliseconds(milliseconds), acknowledged));
	}

	[Theory]
	[InlineData("MOSA.REBOOT: accepted", true)]
	[InlineData("M1 I nova reboot.accepted", true)]
	[InlineData("M1 I nova reboot.accepted reason=host", true)]
	[InlineData("M1 D nova metrics.sample samples=5 cpu_percent=5", false)]
	[InlineData("MOSA.REBOOT: accepted extra", false)]
	[InlineData("M1 W nova reboot.accepted", false)]
	[InlineData("M1 I other reboot.accepted", false)]
	[InlineData("M1 I nova reboot.accepted invalid", false)]
	public void RestartAcknowledgementRequiresAnExplicitValidRecord(string line, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsRebootAcknowledged(line));
	}

	[Theory]
	[InlineData("[Serial Debug]", true)]
	[InlineData("Program::EntryPoint()", true)]
	[InlineData("Nova Windows desktop started.", true)]
	[InlineData("Desktop first frame presented.", true)]
	[InlineData("##PASS##", true)]
	[InlineData("M1 I serial debug.enabled component=\"kernel\"", true)]
	[InlineData("M1 I nova desktop.frame.presented", true)]
	[InlineData("M1 D boot initialize.begin", true)]
	[InlineData("M1 D boot initialize.complete", true)]
	[InlineData("M1 D boot entrypoint.begin", true)]
	[InlineData("M1 D boot entrypoint.complete", true)]
	[InlineData("M1 W serial debug.enabled", false)]
	[InlineData("M1 I nova desktop.frame.presented.extra", false)]
	[InlineData("M1 I serial debug.enabled bogus", false)]
	[InlineData("M1 I serial debug.enabled key=a key=b", false)]
	[InlineData("MOSA.REBOOT: accepted", false)]
	[InlineData("PCI: device", false)]
	public void SuccessfulBootMilestonesDisarmRecovery(string line, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsStartupObserved(line));
	}

	[Theory]
	[InlineData("PCI: bus=0 slot=2 function=0 vendor=8086 device=102", true)]
	[InlineData("M1 I pci device.discovered bus=0 slot=2 function=0 vendor=32902 device=258 class=3 subclass=0 progif=0 revision=9 subsystem_vendor=4136 subsystem=1197 irq=11", true)]
	[InlineData("M1 I pci device.discovered bus=0x0 slot=0x2 function=0x0 vendor=0x8086 device=0x102 class=0x3 subclass=0x0 progif=0x0 revision=0x9 subsystem_vendor=0x1028 subsystem=0x4AD irq=0xB", true)]
	[InlineData("M1 I pci device.discovered bus=0x0 slot=0x20 function=0x0 vendor=0x1 device=0x2", false)]
	[InlineData("M1 I pci device.discovered bus=0x0 slot=0x2 function=0x8 vendor=0x1 device=0x2", false)]
	[InlineData("M1 I pci bar.discovered bus=0 slot=2 function=0 index=0 kind=memory address=3770679296 size=4194304 prefetchable=0", false)]
	[InlineData("M1 I pci device.discovered bus=0 slot=32 function=0 vendor=1 device=2", false)]
	[InlineData("M1 I pci device.discovered bus=0 slot=2 function=8 vendor=1 device=2", false)]
	[InlineData("M1 I pci device.discovered bus=0 slot=2 function=0 vendor=1", false)]
	[InlineData("M1 I pci device.discovered bus=0 slot=2 function=0 vendor=1 device=2 device=3", false)]
	[InlineData("M1 W pci device.discovered bus=0 slot=2 function=0 vendor=1 device=2", false)]
	public void PciInventoryRecognizesLegacyAndStructuredDevices(string line, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsPciDeviceRecord(line));
	}

	[Fact]
	public void M1MemoryRecordsTrackDistinctSlotsAndPreserveValues()
	{
		var inventory = new SerialMonitor.MemoryInventory();
		inventory.Observe("M1 I memory boot_map.physical_end address=2147483648");
		inventory.Observe("M1 D memory boot_map.dump.begin entries=2");
		inventory.Observe("M1 D memory boot_map.entry.start slot=0 address=0");
		inventory.Observe("M1 D memory boot_map.entry.size slot=0 bytes=4096");
		inventory.Observe("M1 D memory boot_map.entry.type slot=0 type=2");
		inventory.Observe("M1 D memory boot_map.entry.size bytes=8192 slot=1 extra=\"spaced value\"");
		inventory.Observe("M1 D memory boot_map.entry.start slot=1 address=4096");
		inventory.Observe("M1 D memory boot_map.entry.type slot=1 type=1");
		inventory.Observe("M1 D memory boot_map.dump.complete");
		inventory.Observe("M1 D memory boot_map.entry.start slot=2 address=12288");

		Assert.Equal(2147483648UL, inventory.AvailableBytes);
		Assert.Equal(2, inventory.ExpectedEntries);
		Assert.Equal(2, inventory.Entries);
		Assert.Contains("map 2/2", SerialMonitor.GetStatus("COM3", TimeSpan.Zero, 0, inventory.Entries, inventory.ExpectedEntries, inventory.AvailableBytes, false, false, TimeSpan.Zero));
	}

	[Fact]
	public void M1MemoryRecordsAcceptHexadecimalPointerAddresses()
	{
		var inventory = new SerialMonitor.MemoryInventory();
		inventory.Observe("M1 I memory boot_map.physical_end address=0x100000000");
		inventory.Observe("M1 D memory boot_map.dump.begin entries=3");
		inventory.Observe("M1 D memory boot_map.entry.start slot=0 address=0x00000000");
		inventory.Observe("M1 D memory boot_map.entry.start slot=1 address=0x0009F000");
		inventory.Observe("M1 D memory boot_map.entry.start slot=2 address=0x0000000100000000");
		inventory.Observe("M1 D memory boot_map.dump.complete");

		Assert.Equal(0x100000000UL, inventory.AvailableBytes);
		Assert.Equal(3, inventory.ExpectedEntries);
		Assert.Equal(3, inventory.Entries);
	}

	[Fact]
	public void LegacyMemoryAndResetRemainSupported()
	{
		var inventory = new SerialMonitor.MemoryInventory();
		inventory.Observe(" > Available Memory: 1073741824");
		inventory.Observe("BootMemoryMap - Dump:");
		inventory.Observe("Entries: 2");
		inventory.Observe("Start: 0x00000000 Size: 0x00001000 Type: 2");
		inventory.Observe("Start: 0x00001000 Size: 0x00001000 Type: 1");
		inventory.Observe("");
		inventory.Observe("Start: ignored");
		Assert.Equal(1073741824UL, inventory.AvailableBytes);
		Assert.Equal(2, inventory.ExpectedEntries);
		Assert.Equal(2, inventory.Entries);
		inventory.Reset();
		Assert.Null(inventory.AvailableBytes);
		Assert.Null(inventory.ExpectedEntries);
		Assert.Equal(0, inventory.Entries);
	}

	[Fact]
	public void InvalidOrIncompleteM1MemoryRecordsDoNotChangeInventory()
	{
		var inventory = new SerialMonitor.MemoryInventory();
		inventory.Observe("M1 I memory boot_map.physical_end address=18446744073709551616");
		inventory.Observe("M1 I memory boot_map.physical_end address=1 address=2");
		inventory.Observe("M1 I memory boot_map.physical_end address=\"1\"");
		inventory.Observe("M1 D memory boot_map.dump.begin entries=1");
		inventory.Observe("M1 D memory boot_map.entry.start slot=0");
		inventory.Observe("M1 D memory boot_map.entry.start slot=1 address=1");
		inventory.Observe("M1 D memory boot_map.entry.start slot=0 address=1 truncated");
		inventory.Observe("M1 D memory boot_map.entry.type slot=0 type=1 type=2");
		Assert.Null(inventory.AvailableBytes);
		Assert.Equal(0, inventory.Entries);
		inventory.Observe("M1 D memory boot_map.entry.start address=0x1000 slot=0");
		Assert.Equal(1, inventory.Entries);
		inventory.Observe("M1 D memory boot_map.dump.begin entries=0");
		Assert.Equal(0, inventory.Entries);
		Assert.Equal(0, inventory.ExpectedEntries);
	}

	[Theory]
	[InlineData(0, 120, false)]
	[InlineData(120, 0, false)]
	[InlineData(29.999, 120, false)]
	[InlineData(120, 29.999, false)]
	[InlineData(30, 30, true)]
	public void SerialOrNetworkActivityResetsRecoveryWatchdog(double serialIdleSeconds, double networkIdleSeconds, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsRebootTimedOut(TimeSpan.Zero, TimeSpan.FromSeconds(120),
			TimeSpan.FromSeconds(serialIdleSeconds), TimeSpan.FromSeconds(networkIdleSeconds)));
	}

	[Theory]
	[InlineData(9999, null)]
	[InlineData(10000, 20)]
	[InlineData(14999, 20)]
	[InlineData(15000, 15)]
	[InlineData(20000, 10)]
	[InlineData(25000, 5)]
	[InlineData(29999, 5)]
	[InlineData(30000, null)]
	public void CountdownStartsAfterTenSecondsAndUpdatesEveryFive(int milliseconds, int? expected)
	{
		var sent = TimeSpan.FromSeconds(100);

		Assert.Equal(expected, SerialMonitor.GetRebootCountdown(sent, sent + TimeSpan.FromMilliseconds(milliseconds)));
	}

	[Fact]
	public void ActivityAndCompletedRebootSuppressCountdown()
	{
		Assert.Null(SerialMonitor.GetRebootCountdown(null, TimeSpan.FromMinutes(5)));
		Assert.Null(SerialMonitor.GetRebootCountdown(TimeSpan.Zero, TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(2)));
		Assert.Null(SerialMonitor.GetRebootCountdown(TimeSpan.Zero, TimeSpan.FromSeconds(25), networkIdle: TimeSpan.FromSeconds(2)));
	}
}
