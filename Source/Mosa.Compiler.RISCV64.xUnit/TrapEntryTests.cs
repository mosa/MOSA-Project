// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.RISCV64.CompilerStages;
using Mosa.Runtime.RISCV64;
using Xunit;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class TrapEntryTests
{
	[Fact]
	public void FrameLayout_IsAlignedAndNonOverlapping()
	{
		Assert.Equal(0, TrapFrame.Size % 16);
		Assert.Equal(16, TrapFrame.StackPointerOffset);
		Assert.Equal(TrapFrame.Size + 16, TrapFrame.FrameOffsetFromStackPointer);
		Assert.Equal(248, TrapFrame.RegisterOffset(31));
		Assert.Equal(256, TrapFrame.ExceptionPCOffset);
		Assert.Equal(296, TrapFrame.FloatingPointOffset);
		Assert.Equal(544, TrapFrame.FloatingPointRegisterOffset(31));
		Assert.Throws<System.ArgumentOutOfRangeException>(() => TrapFrame.RegisterOffset(-1));
		Assert.Throws<System.ArgumentOutOfRangeException>(() => TrapFrame.RegisterOffset(32));
		Assert.Throws<System.ArgumentOutOfRangeException>(() => TrapFrame.FloatingPointRegisterOffset(32));
	}

	[Fact]
	public void Entry_PreservesRegistersAndUsesManagedStackArguments()
	{
		var instructions = RISCV64TrapEntry.BuildInstructions();
		Assert.Equal(0x140292F3u, instructions[0]); // csrrw t0, sscratch, t0: preserve original t0
		Assert.Equal(0x00028063u, instructions[1]); // nested dispatch halts before frame writes
		Assert.Equal(0xDC010293u, instructions[2]); // addi t0, sp, -576: frame below interrupted SP
		Assert.Equal(0x0262B823u, instructions[3]); // save original t1
		Assert.Equal(0x14001373u, instructions[4]); // csrrw t1, sscratch, zero: original t0 and active sentinel
		Assert.Equal(0x0262B423u, instructions[5]); // save original t0
		Assert.Equal(3, instructions.Count(word => word == 0x00002337u)); // FP enable on entry, restore, and final status setup
		Assert.Equal(1, instructions.Count(word => word == 0x00000097u)); // dispatcher AUIPC
		Assert.Equal(0x10200073u, instructions[^1]); // sret
		Assert.Contains(0x00513023u, instructions); // sd t0, 0(sp): managed argument
		Assert.True(instructions.Count > 150);
	}

	[Fact]
	public void Return_RestoresSavedSPIEAndRestoresStackTop()
	{
		var instructions = RISCV64TrapEntry.BuildInstructions(out var restoreOffset);
		Assert.Contains(0x02037313u, instructions); // andi t1, t1, sstatus.SPIE
		Assert.Equal(0x10200073u, instructions[^1]);
		var scratchRestore = instructions.FindIndex(word => word == 0x14031073u); // csrrw zero, sscratch, t1
		Assert.True(scratchRestore >= 0);
		Assert.Equal(0x10200073u, instructions[scratchRestore + 4]);
		Assert.True(restoreOffset > 0 && restoreOffset < instructions.Count * sizeof(uint));
	}
}
