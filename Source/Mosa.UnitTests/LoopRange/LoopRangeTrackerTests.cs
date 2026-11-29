// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.LoopRange;

public static class LoopRangeTrackerTests
{
	[MosaUnitTest]
	public static int CountedLoopWithEarlyBreak()
	{
		// the loop exits early via break when i reaches limit; the result must reflect the early exit
		const int limit = 5;
		var sum = 0;

		for (var i = 0; i < 10; i++)
		{
			if (i == limit)
				break;

			sum += i;
		}

		return sum;
	}

	[MosaUnitTest]
	public static int CountedLoopNoEarlyExit()
	{
		var sum = 0;

		for (var i = 0; i < 10; i++)
		{
			sum += i;
		}

		return sum;
	}
}
