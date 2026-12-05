// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class LoopRangeTrackerStageTests
{
	[Fact]
	public void ComputeMaxValue_GreaterOrEqual_SubtractsOne()
	{
		// loop exits when phi >= 10 with step 1: last staying value is 9, exiting value is at most 10
		Assert.Equal(10L, Stages.LoopRangeTrackerStage.ComputeMaxValue(ConditionCode.GreaterOrEqual, 10L, 1L));
	}

	[Fact]
	public void ComputeMaxValue_Greater_UsesConstantPlusStep()
	{
		// loop exits when phi > 10 with step 1: exiting value is at most 11
		Assert.Equal(11L, Stages.LoopRangeTrackerStage.ComputeMaxValue(ConditionCode.Greater, 10L, 1L));
	}

	[Fact]
	public void ComputeMaxValue_UnsignedGreaterOrEqual_SubtractsOne()
	{
		Assert.Equal(10L, Stages.LoopRangeTrackerStage.ComputeMaxValue(ConditionCode.UnsignedGreaterOrEqual, 10L, 1L));
	}

	[Fact]
	public void ComputeMaxValue_UnsignedGreater_UsesConstantPlusStep()
	{
		Assert.Equal(11L, Stages.LoopRangeTrackerStage.ComputeMaxValue(ConditionCode.UnsignedGreater, 10L, 1L));
	}

	[Theory]
	[InlineData(true, -5L, 1L, false, 10L, ConditionCode.GreaterOrEqual, 0UL, 4294967295UL)]
	[InlineData(true, -10L, 1L, false, -1L, ConditionCode.GreaterOrEqual, 4294967286UL, 4294967295UL)]
	[InlineData(false, -10L, 1L, false, -1L, ConditionCode.GreaterOrEqual, 18446744073709551606UL, 18446744073709551615UL)]
	[InlineData(true, -1L, -1L, false, -10L, ConditionCode.LessOrEqual, 4294967286UL, 4294967295UL)]
	[InlineData(true, -1L, 1L, true, -10L, ConditionCode.LessOrEqual, 4294967286UL, 4294967295UL)]
	[InlineData(true, -10L, -1L, true, -1L, ConditionCode.GreaterOrEqual, 4294967286UL, 4294967295UL)]
	[InlineData(true, 10L, -1L, false, 0L, ConditionCode.LessOrEqual, 0UL, 10UL)]
	[InlineData(true, 10L, 0L, false, 0L, ConditionCode.LessOrEqual, 0UL, 4294967295UL)]
	[InlineData(true, 4294967280L, 1L, true, 10L, ConditionCode.UnsignedLessOrEqual, 10UL, 4294967280UL)]
	[InlineData(true, 0L, 1L, false, 4294967286L, ConditionCode.UnsignedGreaterOrEqual, 0UL, 4294967295UL)]
	[InlineData(true, 4294967290L, -1L, false, 4294967286L, ConditionCode.UnsignedLessOrEqual, 0UL, 4294967295UL)]
	[InlineData(false, 0L, 1L, false, -10L, ConditionCode.UnsignedGreaterOrEqual, 0UL, 18446744073709551615UL)]
	[InlineData(false, 20L, -1L, false, -10L, ConditionCode.UnsignedLessOrEqual, 0UL, 18446744073709551615UL)]
	[InlineData(true, 0L, 1L, false, 10L, ConditionCode.UnsignedGreaterOrEqual, 0UL, 10UL)]
	[InlineData(true, 2147483647L, 1L, false, 10L, ConditionCode.GreaterOrEqual, 0UL, 4294967295UL)]
	[InlineData(true, -2147483648L, -1L, false, -10L, ConditionCode.LessOrEqual, 0UL, 4294967295UL)]
	[InlineData(false, 0L, -9223372036854775808L, true, 10L, ConditionCode.GreaterOrEqual, 0UL, 18446744073709551615UL)]
	public void ProcessLoop_TracksRangeWithoutLosingValues(bool is32Bit, long start, long increment, bool subtract, long bound, ConditionCode exitCondition, ulong expectedMin, ulong expectedMax)
	{
		var blocks = new BasicBlocks();
		var preheader = blocks.CreateBlock();
		var header = blocks.CreateBlock();
		var backedge = blocks.CreateBlock();
		var exit = blocks.CreateBlock();
		var registers = new VirtualRegisters(is32Bit);
		var phiValue = is32Bit ? registers.Allocate32() : registers.Allocate64();
		var nextValue = is32Bit ? registers.Allocate32() : registers.Allocate64();
		Operand Constant(long value) => is32Bit ? Operand.CreateConstant32(value) : Operand.CreateConstant64(value);

		var phi = header.AfterFirst;
		phi.SetInstruction(is32Bit ? IR.Phi32 : IR.Phi64, phiValue, Constant(start), nextValue);
		phi.PhiBlocks = new List<BasicBlock> { preheader, backedge };
		var branch = new Context(phi);
		branch.AppendInstruction(is32Bit ? IR.Branch32 : IR.Branch64, exitCondition, null, phiValue, Constant(bound), exit);
		backedge.AfterFirst.SetInstruction(subtract ? (is32Bit ? IR.Sub32 : IR.Sub64) : (is32Bit ? IR.Add32 : IR.Add64), nextValue, phiValue, Constant(increment));
		header.NextBlocks.Add(backedge);
		header.PreviousBlocks.Add(preheader);
		header.PreviousBlocks.Add(backedge);
		backedge.NextBlocks.Add(header);
		var loop = new Loop(header, backedge);
		loop.AddNode(header);
		loop.AddNode(backedge);

		var method = typeof(LoopRangeTrackerStage).GetMethod("ProcessNode", BindingFlags.Instance | BindingFlags.NonPublic);
		method.Invoke(new LoopRangeTrackerStage(), new object[] { phi, loop });

		Assert.Equal(expectedMin, phiValue.BitValue.MinValue);
		Assert.Equal(expectedMax, phiValue.BitValue.MaxValue);
	}
}
