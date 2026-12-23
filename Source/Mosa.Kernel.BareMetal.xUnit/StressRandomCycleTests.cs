// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class StressRandomCycleTests
{
	[Fact]
	public void WorkersHaveIndependentIntervalsOfOneToFiveSeconds()
	{
		var cycle = new StressRandomCycle(4);
		var enabled = cycle.Start(12345);
		Assert.True(enabled <= 15);
		var elapsed = new int[4];
		var durationsSeen = new bool[4, 6];
		var sawPartialChange = false;

		for (var second = 0; second < 500; second++)
		{
			var changed = cycle.Advance(1);
			Assert.True(changed <= 15);
			sawPartialChange |= changed != 0 && changed != 15;
			for (var index = 0; index < 4; index++)
			{
				elapsed[index]++;
				if ((changed & (1u << index)) == 0)
				{
					Assert.InRange(elapsed[index], 1, 4);
					continue;
				}
				Assert.InRange(elapsed[index], 1, 5);
				durationsSeen[index, elapsed[index]] = true;
				elapsed[index] = 0;
			}
		}

		Assert.True(sawPartialChange);
		for (var index = 0; index < 4; index++)
			for (var duration = 1; duration <= 5; duration++)
				Assert.True(durationsSeen[index, duration]);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(12345u)]
	public void StartingAgainResetsTheSequence(uint seed)
	{
		var cycle = new StressRandomCycle(4);
		var initial = cycle.Start(seed);
		var first = cycle.Advance(1);
		var second = cycle.Advance(1);

		Assert.Equal(initial, cycle.Start(seed));
		Assert.Equal(0u, cycle.Advance(0));
		Assert.Equal(first, cycle.Advance(1));
		Assert.Equal(second, cycle.Advance(1));
	}

	[Fact]
	public void DelayedUpdateChangesEveryExpiredWorkerOnlyOnce()
	{
		var cycle = new StressRandomCycle(4);
		cycle.Start(12345);
		Assert.Equal(15u, cycle.Advance(10));
		Assert.Equal(0u, cycle.Advance(0));
	}
}
