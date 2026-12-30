// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.Intel;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class IoApicControllerTests
{
	private sealed class Registers : IIoApicRegisters
	{
		internal readonly uint[] Values = new uint[256];
		internal bool IgnoreWrites;
		internal int IgnoreRegister = -1;

		internal Registers(uint count)
		{
			Values[1] = (count - 1) << 16 | 0x11;
		}

		public uint Read(byte register) => Values[register];

		public void Write(byte register, uint value)
		{
			if (!IgnoreWrites && register != IgnoreRegister)
				Values[register] = value;
		}
	}

	[Fact]
	public void MasksEveryPinAndProgramsFixedPhysicalDestination()
	{
		var registers = new Registers(24);
		for (var index = 0; index < 24; index++)
			registers.Values[0x10 + index * 2] = 0x20;
		var controller = new IoApicController(registers, 24);
		Platform.Interrupt.State = 512;

		Assert.Equal(24u, controller.GlobalSystemInterruptBase);
		Assert.Equal(24u, controller.RedirectionCount);
		Assert.True(controller.Contains(24));
		Assert.True(controller.Contains(47));
		Assert.False(controller.Contains(23));
		Assert.False(controller.Contains(48));
		Assert.True(controller.TryMaskAll());
		Assert.False(controller.TrySetMasked(35, false));
		for (var index = 0; index < 24; index++)
			Assert.Equal(0x10020u, registers.Values[0x10 + index * 2]);

		Assert.True(controller.TryConfigureMasked(35, 75, 3, true, true));
		Assert.Equal(0x1A04Bu, registers.Values[0x26]);
		Assert.Equal(0x03000000u, registers.Values[0x27]);
		Assert.True(controller.TrySetMasked(35, false));
		Assert.Equal(0xA04Bu, registers.Values[0x26]);
		Assert.True(controller.TrySetMasked(35, true));
		Assert.True(controller.TryConfigureMasked(35, 75, 0, false, false));
		Assert.Equal(0x1004Bu, registers.Values[0x26]);
		Assert.Equal(0u, registers.Values[0x27]);
		Assert.Equal(512u, Platform.Interrupt.State);
	}

	[Fact]
	public void RejectsRetargetingLiveOrUnsettledLevelInterrupts()
	{
		var registers = new Registers(1);
		var controller = new IoApicController(registers, 0);
		Assert.False(controller.TryConfigureMasked(0, 40, 1, true, true));
		registers.Values[0x10] = 0x14000;
		Assert.False(controller.TryConfigureMasked(0, 40, 1, true, true));
		registers.Values[0x10] = 0x11000;
		Assert.False(controller.TryConfigureMasked(0, 40, 1, true, true));
		Assert.False(controller.TryConfigureMasked(1, 40, 1, true, true));
		Assert.False(controller.TryConfigureMasked(0, 31, 1, true, true));
		Assert.False(controller.TryConfigureMasked(0, 245, 1, true, true));
		Assert.False(controller.TrySetMasked(1, false));
		Assert.Equal(0u, registers.Values[0x11]);
	}

	[Fact]
	public void MaskFailureStillAttemptsOtherPinsAndInvalidatesConfiguration()
	{
		var registers = new Registers(2);
		var controller = new IoApicController(registers, 0);
		Assert.True(controller.TryMaskAll());
		Assert.True(controller.TryConfigureMasked(0, 40, 0, false, false));
		Assert.True(controller.TryConfigureMasked(1, 41, 0, false, false));
		Assert.True(controller.TrySetMasked(0, false));
		Assert.True(controller.TrySetMasked(1, false));

		registers.IgnoreRegister = 0x10;
		Assert.False(controller.TryMaskAll());
		Assert.Equal(0x10000u, registers.Values[0x12] & 0x10000u);
		Assert.False(controller.TrySetMasked(0, false));
		Assert.False(controller.TrySetMasked(1, false));
	}

	[Fact]
	public void ReportsWriteFailureAndRejectsUnsupportedRanges()
	{
		var registers = new Registers(1) { IgnoreWrites = true };
		var controller = new IoApicController(registers, 0);
		Assert.False(controller.TryMaskAll());
		registers.Values[0x10] = 0x10000;
		Assert.False(controller.TryConfigureMasked(0, 40, 1, true, true));
		Assert.False(controller.TrySetMasked(0, false));
		Assert.Throws<ArgumentNullException>(() => new IoApicController(null, 0));
		Assert.Throws<InvalidOperationException>(() => new IoApicController(new Registers(121), 0));
		Assert.Throws<InvalidOperationException>(() => new IoApicController(new Registers(2), uint.MaxValue));
	}
}
