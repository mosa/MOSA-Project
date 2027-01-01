// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.Intel;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class IntelTCOWatchdogTests
{
	[Fact]
	public void ConstructionDoesNotWriteOrArmTheWatchdog()
	{
		var registers = new FakeRegisters();
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.IsArmed);
		Assert.Equal(0, registers.WriteCount);
	}

	[Fact]
	public void StopRefusesToSilentlyAdoptAnAlreadyRunningFirmwareTimer()
	{
		var registers = new FakeRegisters { Control = 0 };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.Stop());
		Assert.Equal(0, registers.WriteCount);
	}

	[Fact]
	public void ExplicitStartFeedsAndStopsWhileRestoringNoRebootState()
	{
		var registers = new FakeRegisters { Control = 0x0900, Timer = 0xFC00, GCS = 0x20 };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.True(watchdog.Start(30));
		Assert.True(watchdog.IsArmed);
		Assert.Equal((ushort)0xFC32, registers.Timer);
		Assert.Equal(1, registers.Reload);
		Assert.Equal(0, registers.Control & 0x0800);
		Assert.NotEqual(0, registers.Control & 0x0100);
		Assert.False(registers.WroteNmiNow);
		Assert.Equal(0u, registers.GCS & 0x20);

		registers.Reload = 0;
		Assert.True(watchdog.Feed());
		Assert.Equal(1, registers.Reload);

		Assert.True(watchdog.Stop());
		Assert.False(watchdog.IsArmed);
		Assert.NotEqual(0, registers.Control & 0x0800);
		Assert.NotEqual(0, registers.Control & 0x0100);
		Assert.False(registers.WroteNmiNow);
		Assert.NotEqual(0u, registers.GCS & 0x20);
	}

	[Theory]
	[InlineData(3u, 5)]
	[InlineData(614u, 1023)]
	public void StartAcceptsTheSupportedTimeoutBounds(uint timeout, int expectedTicks)
	{
		var registers = new FakeRegisters { Control = 0x0800 };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.True(watchdog.Start(timeout));
		Assert.Equal(expectedTicks, registers.Timer & 0x03FF);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(2u)]
	[InlineData(615u)]
	public void InvalidTimeoutsMakeNoRegisterChanges(uint timeout)
	{
		var registers = new FakeRegisters { Control = 0x0800 };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.Start(timeout));
		Assert.Equal(0, registers.WriteCount);
		Assert.False(watchdog.IsArmed);
	}

	[Theory]
	[InlineData(0x1800)]
	[InlineData(0x0000)]
	public void LockedOrAlreadyRunningTimerIsNotModified(ushort control)
	{
		var registers = new FakeRegisters { Control = control };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.Start(30));
		Assert.Equal(0, registers.WriteCount);
		Assert.Equal(control, registers.Control);
	}

	[Fact]
	public void FailureToClearNoRebootDoesNotStartTimer()
	{
		var registers = new FakeRegisters { Control = 0x0800, GCS = 0x20, IgnoreGCSWrites = true };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.Start(30));
		Assert.False(watchdog.IsArmed);
		Assert.NotEqual(0, registers.Control & 0x0800);
		Assert.NotEqual(0u, registers.GCS & 0x20);
	}

	[Fact]
	public void StartFailureToUnhaltTimerRestoresNoRebootState()
	{
		var registers = new FakeRegisters { Control = 0x0800, GCS = 0x20, IgnoreControlWrites = true };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.Start(30));
		Assert.False(watchdog.IsArmed);
		Assert.NotEqual(0, registers.Control & 0x0800);
		Assert.NotEqual(0u, registers.GCS & 0x20);
	}

	[Fact]
	public void ExplicitStartClearsOnlyTimeoutStatusBits()
	{
		var registers = new FakeRegisters { Control = 0x0800, Status1 = 0x0108, Status2 = 0x0006 };
		var watchdog = new IntelTCOWatchdogController(registers);
		Assert.True(watchdog.Start(30));
		Assert.Equal((ushort)0x0100, registers.Status1);
		Assert.Equal((ushort)0x0004, registers.Status2);
	}

	[Fact]
	public void StuckTimeoutStatusPreventsArming()
	{
		var registers = new FakeRegisters { Control = 0x0800, Status1 = 0x0008, IgnoreStatusWrites = true };
		var watchdog = new IntelTCOWatchdogController(registers);
		Assert.False(watchdog.Start(30));
		Assert.False(watchdog.IsArmed);
		Assert.Equal((ushort)0x0800, registers.Control);
	}

	[Fact]
	public void StartRefusesWhenTCOEventsAreRoutedToSmi()
	{
		var registers = new FakeRegisters { Control = 0x0800, SMIEnable = 0x2000 };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.Start(30));
		Assert.Equal(0, registers.WriteCount);
		Assert.False(watchdog.IsArmed);
	}

	[Fact]
	public void SmiRoutingChangeBeforeUnhaltLeavesTimerStopped()
	{
		var registers = new FakeRegisters { Control = 0x0800, GCS = 0x20, EnableSMIOnSecondRead = true };
		var watchdog = new IntelTCOWatchdogController(registers);

		Assert.False(watchdog.Start(30));
		Assert.False(watchdog.IsArmed);
		Assert.NotEqual(0, registers.Control & 0x0800);
		Assert.NotEqual(0u, registers.GCS & 0x20);
	}

	[Fact]
	public void StopFailsClosedIfHardwareLocksAfterStart()
	{
		var registers = new FakeRegisters { Control = 0x0800, GCS = 0x20 };
		var watchdog = new IntelTCOWatchdogController(registers);
		Assert.True(watchdog.Start(30));

		registers.Control |= 0x1000;
		Assert.False(watchdog.Stop());
		Assert.True(watchdog.IsArmed);
		Assert.Equal(0, registers.Control & 0x0800);
		Assert.Equal(0u, registers.GCS & 0x20);
	}

	[Fact]
	public void ResourceDiscoveryRequiresEnabledAlignedIntelRegisters()
	{
		Assert.True(IntelTCOWatchdogResources.TryGetTCOBase(0x0401, 0x80, out var tcoBase, out var smiEnablePort));
		Assert.Equal((ushort)0x0460, tcoBase);
		Assert.Equal((ushort)0x0430, smiEnablePort);
		Assert.False(IntelTCOWatchdogResources.TryGetTCOBase(0x0401, 0, out _, out _));
		Assert.False(IntelTCOWatchdogResources.TryGetTCOBase(0x0001, 0x80, out _, out _));
		Assert.False(IntelTCOWatchdogResources.TryGetTCOBase(uint.MaxValue, 0x80, out _, out _));
		Assert.False(IntelTCOWatchdogResources.TryGetTCOBase(0x0401, byte.MaxValue, out _, out _));

		Assert.True(IntelTCOWatchdogResources.TryGetGCSPage(0xFED1C001, out var pageBase, out var offset));
		Assert.Equal(0xFED1F000u, pageBase);
		Assert.Equal(0x410u, offset);
		Assert.False(IntelTCOWatchdogResources.TryGetGCSPage(0xFED1C000, out _, out _));
		Assert.False(IntelTCOWatchdogResources.TryGetGCSPage(uint.MaxValue, out _, out _));
		Assert.True(IntelTCOWatchdogResources.TryGetGCSPage(0xFFFFC001, out var finalPage, out var finalOffset));
		Assert.Equal(0xFFFFF000u, finalPage);
		Assert.Equal(0x410u, finalOffset);
	}

	[Fact]
	public void OnlyICH10LpcBridgeIdsAreSupported()
	{
		Assert.True(IntelTCOWatchdogResources.IsSupportedLPCDevice(0x3A14));
		Assert.True(IntelTCOWatchdogResources.IsSupportedLPCDevice(0x3A16));
		Assert.True(IntelTCOWatchdogResources.IsSupportedLPCDevice(0x3A18));
		Assert.True(IntelTCOWatchdogResources.IsSupportedLPCDevice(0x3A1A));
		Assert.False(IntelTCOWatchdogResources.IsSupportedLPCDevice(0x2918));
		Assert.False(IntelTCOWatchdogResources.IsSupportedLPCDevice(0x3A1E));
		Assert.False(IntelTCOWatchdogResources.IsSupportedLPCDevice(0x1234));
	}

	private sealed class FakeRegisters : IIntelTCORegisterAccess
	{
		public ushort Control;
		public ushort Timer;
		public ushort Reload;
		public ushort Status1;
		public ushort Status2;
		public bool IgnoreStatusWrites;
		public uint GCS;
		public uint SMIEnable;
		public int WriteCount;
		public bool IgnoreGCSWrites;
		public bool IgnoreControlWrites;
		public bool WroteNmiNow;
		public bool EnableSMIOnSecondRead;
		private int smiEnableReadCount;

		public ushort Read16(uint offset) => offset switch
		{
			0x00 => Reload,
			0x04 => Status1,
			0x06 => Status2,
			0x08 => Control,
			0x12 => Timer,
			_ => 0
		};

		public void Write16(uint offset, ushort value)
		{
			WriteCount++;
			switch (offset)
			{
				case 0x00: Reload = value; break;
				case 0x04: if (!IgnoreStatusWrites) Status1 &= (ushort)~value; break;
				case 0x06: if (!IgnoreStatusWrites) Status2 &= (ushort)~value; break;
				case 0x08:
					if (!IgnoreControlWrites)
					{
						WroteNmiNow |= (value & 0x0100) != 0;
						var nmiNow = (ushort)(Control & 0x0100);
						if ((value & 0x0100) != 0)
							nmiNow ^= 0x0100;
						Control = (ushort)((value & ~0x0100) | nmiNow);
					}
					break;
				case 0x12: Timer = value; break;
			}
		}

		public uint ReadSMIEnable()
		{
			smiEnableReadCount++;
			return EnableSMIOnSecondRead && smiEnableReadCount > 1 ? 0x2000u : SMIEnable;
		}

		public uint ReadGCS() => GCS;

		public void WriteGCS(uint value)
		{
			WriteCount++;
			if (!IgnoreGCSWrites)
				GCS = value;
		}
	}
}
