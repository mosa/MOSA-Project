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

	[MosaUnitTest]
	public static int CountedLoopWithReturn()
	{
		// the loop has two exits (return and normal); the range analysis must skip it
		for (var i = 0; i < 10; i++)
		{
			if (i == 7)
				return i * 100;
		}

		return -1;
	}

	[MosaUnitTest]
	public static int CountedLoopTwoBreaks()
	{
		// two break exits; the range analysis must skip the loop
		var sum = 0;

		for (var i = 0; i < 10; i++)
		{
			if (i == 3)
				break;

			if (i == 8)
				break;

			sum += i;
		}

		return sum;
	}
}
