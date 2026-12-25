// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.HardwareServices;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class SerialMonitorTests
{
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
	}

	[Theory]
	[InlineData("[Serial Debug]", true)]
	[InlineData("Program::EntryPoint()", true)]
	[InlineData("Nova Windows desktop started.", true)]
	[InlineData("Desktop first frame presented.", true)]
	[InlineData("##PASS##", true)]
	[InlineData("MOSA.REBOOT: accepted", false)]
	[InlineData("PCI: device", false)]
	public void SuccessfulBootMilestonesDisarmRecovery(string line, bool expected)
	{
		Assert.Equal(expected, SerialMonitor.IsStartupObserved(line));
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
