// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Optimization;

public static class LoopStrengthReductionInductionTests
{
	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(9)]
	public static int Ascending(int count)
	{
		var sum = 0;
		for (var i = 2; i < count; i += 2)
		{
			sum += i * 3;
		}

		return sum;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(6)]
	public static int Descending(int count)
	{
		var sum = 0;
		for (var i = 15; i > count; i -= 2)
		{
			sum += i * 5;
		}

		return sum;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(5)]
	public static int Wrapping32(int count)
	{
		var sum = 0;
		var i = int.MaxValue - 1;
		for (var n = 0; n < count; n++)
		{
			sum = unchecked(sum + i * 7);
			i = unchecked(i + 2);
		}

		return sum;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(5)]
	public static long Wrapping64(int count)
	{
		long sum = 0;
		var i = long.MaxValue - 1;
		for (var n = 0; n < count; n++)
		{
			sum = unchecked(sum + i * 11);
			i = unchecked(i + 2);
		}

		return sum;
	}
}
