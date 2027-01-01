// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Basic;

public static class ParameterPromotionTests
{
	[MosaUnitTest(Series = "I8I8")]
	public static long BranchMerge(long value, long other)
	{
		if (other < 0)
		{
			value = -value;
			other = -other;
		}

		return value + other;
	}

	[MosaUnitTest(Series = "I4I4")]
	public static int PreviousValue(int value, int other)
	{
		return value + (value = other);
	}

	[MosaUnitTest(Series = "U4U4")]
	public static uint Loop(uint value, uint count)
	{
		count &= 7;

		while (count != 0)
		{
			value = value * 3 + count;
			count--;
		}

		return value;
	}

	[MosaUnitTest(Series = "I4I4")]
	public static int ConditionalLoop(int value, int count)
	{
		if (count < 0)
			return value;

		count &= 7;

		while (count != 0)
		{
			value = value * 3 + count;
			count--;
		}

		return value;
	}

	[MosaUnitTest(Series = "I8I8")]
	public static long AddressTaken(long value, long other)
	{
		value = other;
		Increment(ref value);
		return value + other;
	}

	private static void Increment(ref long value)
	{
		value++;
	}

	[MosaUnitTest(Series = "I4I4")]
	public static int NarrowParameter(int value, int other)
	{
		return AssignByte((byte)value, other);
	}

	private static int AssignByte(byte value, int other)
	{
		value = (byte)other;
		return value;
	}
}
