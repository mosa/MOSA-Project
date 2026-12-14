// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Basic;

public static class ConvFloatTests
{
	[MosaUnitTest(Series = "R4")]
	public static double ConvR4R8(float a)
	{
		return a;
	}

	[MosaUnitTest(Series = "R8")]
	public static float ConvR8R4(double a)
	{
		return (float)a;
	}

	[MosaUnitTest(Series = "R8")]
	public static long ConvR8Bits(double a)
	{
		return System.BitConverter.DoubleToInt64Bits(a);
	}

	[MosaUnitTest(Series = "R4")]
	public static long ConvR4I8(float a)
	{
		return (long)a;
	}

	[MosaUnitTest(Series = "R4")]
	public static ulong ConvR4U8(float a)
	{
		return (ulong)a;
	}

	[MosaUnitTest(Series = "R8")]
	public static long ConvR8I8(double a)
	{
		return (long)a;
	}

	[MosaUnitTest(Series = "R8")]
	public static ulong ConvR8U8(double a)
	{
		return (ulong)a;
	}

	public static int ConvR4I4(float a)
	{
		return (int)a;
	}

	[MosaUnitTest(0.0f)]
	[MosaUnitTest(1.0f)]
	[MosaUnitTest(2.0f)]
	[MosaUnitTest(3.0f)]
	[MosaUnitTest(100000.0f)]
	[MosaUnitTest(-1.0f)]
	[MosaUnitTest(-2.0f)]
	[MosaUnitTest(-100000.0f)]
	public static uint ConvR4U4(float a)
	{
		return (uint)a;
	}

	[MosaUnitTest(Series = "R8")]
	public static int ConvR8I4(double a)
	{
		return (int)a;
	}

	[MosaUnitTest(0d)]
	[MosaUnitTest(1d)]
	[MosaUnitTest(2d)]
	[MosaUnitTest(3d)]
	[MosaUnitTest(100000.0d)]
	[MosaUnitTest(-1d)]
	[MosaUnitTest(-2d)]
	[MosaUnitTest(-1.00012d)]
	[MosaUnitTest(17.0002501d)]
	[MosaUnitTest(23d)]
	[MosaUnitTest(-23d)]
	[MosaUnitTest(-17.0002501d)]
	public static uint ConvR8U4(double a)
	{
		return (uint)a;
	}

	[MosaUnitTest(0x00FFFFFFu)]
	[MosaUnitTest(0x01000001u)]
	[MosaUnitTest(0x80000000u)]
	[MosaUnitTest(0x80000001u)]
	[MosaUnitTest(0xFFFFFFFFu)]
	public static float ConvU4R4(uint value)
	{
		return value;
	}

	[MosaUnitTest(0x7FFFFFFFu)]
	[MosaUnitTest(0x80000000u)]
	[MosaUnitTest(0xFFFFFFFFu)]
	public static double ConvU4R8(uint value)
	{
		return value;
	}

	[MosaUnitTest(0L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest((long)int.MaxValue)]
	[MosaUnitTest((long)int.MinValue)]
	[MosaUnitTest(2147483648L)]
	[MosaUnitTest(-2147483649L)]
	[MosaUnitTest(9007199254740993L)]
	[MosaUnitTest(-9007199254740993L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(long.MaxValue)]
	public static double ConvI8R8(long value)
	{
		return value;
	}

	[MosaUnitTest(9007199254740991UL)]
	[MosaUnitTest(9007199254740992UL)]
	[MosaUnitTest(9007199254740993UL)]
	[MosaUnitTest(0x8000000000000000UL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static double ConvU8R8(ulong value)
	{
		return value;
	}
}
