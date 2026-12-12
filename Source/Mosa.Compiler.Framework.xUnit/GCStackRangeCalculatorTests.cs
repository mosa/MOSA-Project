// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class GCStackRangeCalculatorTests
{
	[Fact]
	public void NoLoops_RangeUnchanged()
	{
		Assert.Equal(20, GCStackRangeCalculator.ExtendEndForLoops(10, 20, []));
	}

	[Fact]
	public void RangeOutsideLoop_Unchanged()
	{
		Assert.Equal(20, GCStackRangeCalculator.ExtendEndForLoops(10, 20, [(30, 40)]));
		Assert.Equal(20, GCStackRangeCalculator.ExtendEndForLoops(10, 20, [(0, 5)]));
	}

	[Fact]
	public void RangeInsideLoop_ExtendedToBackedge()
	{
		Assert.Equal(41, GCStackRangeCalculator.ExtendEndForLoops(10, 20, [(5, 40)]));
	}

	[Fact]
	public void RangeStartingBeforeLoopAndEndingInside_ExtendedToBackedge()
	{
		Assert.Equal(41, GCStackRangeCalculator.ExtendEndForLoops(2, 20, [(10, 40)]));
	}

	[Fact]
	public void RangeEndingExactlyAtLoopStart_NotExtended()
	{
		Assert.Equal(10, GCStackRangeCalculator.ExtendEndForLoops(2, 10, [(10, 40)]));
	}

	[Fact]
	public void NestedAndChainedLoops_ExtendToFixpoint()
	{
		Assert.Equal(81, GCStackRangeCalculator.ExtendEndForLoops(10, 20, [(50, 80), (15, 60)]));
	}

	[Fact]
	public void RangeAlreadyCoveringLoop_Unchanged()
	{
		Assert.Equal(100, GCStackRangeCalculator.ExtendEndForLoops(0, 100, [(10, 40)]));
	}
}
