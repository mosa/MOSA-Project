// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Optimization;

public static class OptimizationRuleTests
{
	[MosaUnitTest(Series = "I4")]
	public static int AndWithComplement32(int value)
	{
		return value & ~value;
	}

	[MosaUnitTest(Series = "I4")]
	public static int OrWithComplement32(int value)
	{
		return value | ~value;
	}

	[MosaUnitTest(Series = "I4")]
	public static int XorWithComplement32(int value)
	{
		return value ^ ~value;
	}

	[MosaUnitTest(Series = "I8")]
	public static long AndWithComplement64(long value)
	{
		return value & ~value;
	}

	[MosaUnitTest(Series = "I8")]
	public static long OrWithComplement64(long value)
	{
		return value | ~value;
	}

	[MosaUnitTest(Series = "I8")]
	public static long XorWithComplement64(long value)
	{
		return value ^ ~value;
	}

	[MosaUnitTest(0, 0)]
	[MosaUnitTest(1, -1)]
	[MosaUnitTest(-1, int.MinValue)]
	[MosaUnitTest(int.MinValue, int.MaxValue)]
	[MosaUnitTest(int.MaxValue, 0x55555555)]
	public static int AndAbsorption32(int value, int other)
	{
		return value & (value | other);
	}

	[MosaUnitTest(0, 0)]
	[MosaUnitTest(1, -1)]
	[MosaUnitTest(-1, int.MinValue)]
	[MosaUnitTest(int.MinValue, int.MaxValue)]
	[MosaUnitTest(int.MaxValue, 0x55555555)]
	public static int OrAbsorption32(int value, int other)
	{
		return value | (value & other);
	}

	[MosaUnitTest(0L, 0L)]
	[MosaUnitTest(1L, -1L)]
	[MosaUnitTest(-1L, long.MinValue)]
	[MosaUnitTest(long.MinValue, long.MaxValue)]
	[MosaUnitTest(long.MaxValue, 0x5555555555555555L)]
	public static long AndAbsorption64(long value, long other)
	{
		return value & (value | other);
	}

	[MosaUnitTest(0L, 0L)]
	[MosaUnitTest(1L, -1L)]
	[MosaUnitTest(-1L, long.MinValue)]
	[MosaUnitTest(long.MinValue, long.MaxValue)]
	[MosaUnitTest(long.MaxValue, 0x5555555555555555L)]
	public static long OrAbsorption64(long value, long other)
	{
		return value | (value & other);
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(31)]
	[MosaUnitTest(32)]
	[MosaUnitTest(int.MaxValue)]
	public static int ShiftLeftZero32(int count)
	{
		return 0 << count;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(63)]
	[MosaUnitTest(64)]
	[MosaUnitTest(int.MaxValue)]
	public static long ShiftLeftZero64(int count)
	{
		return 0L << count;
	}

	[MosaUnitTest(false, 0)]
	[MosaUnitTest(false, int.MinValue)]
	[MosaUnitTest(true, int.MaxValue)]
	public static int ConditionalSameResult32(bool condition, int value)
	{
		return condition ? value : value;
	}

	[MosaUnitTest(false, 0L)]
	[MosaUnitTest(false, long.MinValue)]
	[MosaUnitTest(true, long.MaxValue)]
	public static long ConditionalSameResult64(bool condition, long value)
	{
		return condition ? value : value;
	}

	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(2)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static int RemainderZeroSigned32(int divisor)
	{
		return 0 % divisor;
	}

	[MosaUnitTest(1U)]
	[MosaUnitTest(2U)]
	[MosaUnitTest(uint.MaxValue)]
	public static uint RemainderZeroUnsigned32(uint divisor)
	{
		return 0U % divisor;
	}

	[MosaUnitTest(1L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(2L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(long.MaxValue)]
	public static long RemainderZeroSigned64(long divisor)
	{
		return 0L % divisor;
	}

	[MosaUnitTest(1UL)]
	[MosaUnitTest(2UL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static ulong RemainderZeroUnsigned64(ulong divisor)
	{
		return 0UL % divisor;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(127)]
	[MosaUnitTest(128)]
	[MosaUnitTest(255)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static int SignExtend8To16To32(int value)
	{
		return (int)(short)(sbyte)value;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(127)]
	[MosaUnitTest(128)]
	[MosaUnitTest(255)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static long SignExtend8To16To64(int value)
	{
		return (long)(short)(sbyte)value;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(127)]
	[MosaUnitTest(128)]
	[MosaUnitTest(255)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static long SignExtend8To32To64(int value)
	{
		return (long)(int)(sbyte)value;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(short.MinValue)]
	[MosaUnitTest(short.MaxValue)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static long SignExtend16To32To64(int value)
	{
		return (long)(int)(short)value;
	}
}
