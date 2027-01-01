// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Optimization;

public static class ArithmeticStrengthReductionTests
{
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(int.MaxValue)]
	public static int Negate32(int value)
	{
		return unchecked(-value);
	}

	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(0L)]
	[MosaUnitTest(1L)]
	[MosaUnitTest(long.MaxValue)]
	public static long Negate64(long value)
	{
		return unchecked(-value);
	}

	[MosaUnitTest(Series = "I4")]
	public static int AddSame32(int value)
	{
		return value + value;
	}

	[MosaUnitTest(Series = "I8")]
	public static long AddSame64(long value)
	{
		return value + value;
	}

	[MosaUnitTest(-2147483648)]
	[MosaUnitTest(-17)]
	[MosaUnitTest(-9)]
	[MosaUnitTest(-7)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(7)]
	[MosaUnitTest(9)]
	[MosaUnitTest(2147483647)]
	public static int DivideSigned32By8(int value)
	{
		return value / 8;
	}

	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(-17L)]
	[MosaUnitTest(-9L)]
	[MosaUnitTest(-7L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(0L)]
	[MosaUnitTest(1L)]
	[MosaUnitTest(7L)]
	[MosaUnitTest(9L)]
	[MosaUnitTest(long.MaxValue)]
	public static long DivideSigned64By8(long value)
	{
		return value / 8L;
	}

	[MosaUnitTest(1464716913)]
	[MosaUnitTest(-1464716913)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static int DivideSigned32ByNegativePowerOfTwo(int value)
	{
		return value / -134217728;
	}

	[MosaUnitTest(516998952)]
	[MosaUnitTest(-516998952)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static int DivideSigned32ByNegative16(int value)
	{
		return value / -16;
	}

	[MosaUnitTest(1464716913L)]
	[MosaUnitTest(-1464716913L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(long.MaxValue)]
	public static long DivideSigned64ByNegativePowerOfTwo(long value)
	{
		return value / -134217728L;
	}

	[MosaUnitTest(516998952L)]
	[MosaUnitTest(-516998952L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(long.MaxValue)]
	public static long DivideSigned64ByNegative16(long value)
	{
		return value / -16L;
	}

	[MosaUnitTest(Series = "I4")]
	public static int CombineLeftShift32(int value)
	{
		return (value << 3) << 5;
	}

	[MosaUnitTest(Series = "I8")]
	public static long CombineLeftShift64(long value)
	{
		return (value << 3) << 5;
	}

	[MosaUnitTest(Series = "U4")]
	public static uint CombineLogicalRightShift32(uint value)
	{
		return (value >> 3) >> 5;
	}

	[MosaUnitTest(Series = "U8")]
	public static ulong CombineLogicalRightShift64(ulong value)
	{
		return (value >> 3) >> 5;
	}

	[MosaUnitTest(Series = "I4")]
	public static int CombineArithmeticRightShift32(int value)
	{
		return (value >> 3) >> 5;
	}

	[MosaUnitTest(Series = "I8")]
	public static long CombineArithmeticRightShift64(long value)
	{
		return (value >> 3) >> 5;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static int NestedLeftShiftCountsWrap32(int value)
	{
		return (value << 31) << 31;
	}

	[MosaUnitTest(0L)]
	[MosaUnitTest(1L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(long.MaxValue)]
	public static long NestedLeftShiftCountsWrap64(long value)
	{
		return (value << 63) << 63;
	}
}
