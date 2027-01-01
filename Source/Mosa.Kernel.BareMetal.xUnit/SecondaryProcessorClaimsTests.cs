// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.ARM64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class SecondaryProcessorClaimsTests
{
	[Fact]
	public void DistinctSlotsCanBeClaimedOnce()
	{
		var slots = new int[4];

		Assert.True(SecondaryProcessorClaims.TryClaim(slots, 1));
		Assert.False(SecondaryProcessorClaims.TryClaim(slots, 1));
		Assert.True(SecondaryProcessorClaims.TryClaim(slots, 2));
		Assert.True(SecondaryProcessorClaims.TryClaim(slots, 3));
		Assert.Equal(new[] { 0, 1, 1, 1 }, slots);
	}

	[Fact]
	public void ConcurrentDuplicateClaimsHaveExactlyOneWinner()
	{
		var slots = new int[2];
		var winners = 0;

		Parallel.For(0, 64, _ =>
		{
			if (SecondaryProcessorClaims.TryClaim(slots, 1))
				Interlocked.Increment(ref winners);
		});

		Assert.Equal(1, winners);
		Assert.Equal(1, slots[1]);
		Assert.Equal(0, slots[0]);
	}
}
