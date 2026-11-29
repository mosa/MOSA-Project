// Copyright (c) MOSA Project. Licensed under the New BSD License.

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
}
