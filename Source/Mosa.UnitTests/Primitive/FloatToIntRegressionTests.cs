// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests.Primitive;

public static class FloatToIntRegressionTests
{
	[MosaUnitTest(0x00000000)]
	[MosaUnitTest(0x3FC00000)]
	[MosaUnitTest(unchecked((int)0xBFC00000))]
	[MosaUnitTest(0x4EFFFFFF)]
	[MosaUnitTest(unchecked((int)0xCF000000))]
	[MosaUnitTest(0x7F800000)]
	[MosaUnitTest(unchecked((int)0xFF800000))]
	[MosaUnitTest(unchecked((int)0xFFC00000))]
	[MosaUnitTest(0x7FC00000)]
	[MosaUnitTest(0x7F800001)]
	[MosaUnitTest(0x4F000000)]
	[MosaUnitTest(0x4F000001)]
	[MosaUnitTest(unchecked((int)0xCF000001))]
	[MosaUnitTest(0x7149F2CA)]
	public static bool SingleMatchesDouble(int bits)
	{
		var value = BitConverter.Int32BitsToSingle(bits);

		return (int)value == (int)(double)value;
	}

	[MosaUnitTest(0x4F000000)]
	[MosaUnitTest(0x4F000001)]
	[MosaUnitTest(0x7F7FFFFF)]
	public static bool PositiveOverflowMatchesInfinity(int bits)
	{
		var value = BitConverter.Int32BitsToSingle(bits);
		var infinity = BitConverter.Int32BitsToSingle(0x7F800000);

		return (int)value == (int)infinity;
	}

	[MosaUnitTest(0x417000001C000000L, 16777217L)]
	[MosaUnitTest(unchecked((long)0xC17000001C000000UL), -16777217L)]
	[MosaUnitTest(0x7FF8000000000000L, 0L)]
	public static bool DoubleToLongPreservesDoublePrecision(long bits, long expected)
	{
		var value = BitConverter.Int64BitsToDouble(bits);

		return (long)value == expected;
	}

	[MosaUnitTest(0x3FC00000, 1UL)]
	[MosaUnitTest(0x5F000000, 9223372036854775808UL)]
	[MosaUnitTest(0x5F7FFFFF, 18446742974197923840UL)]
	[MosaUnitTest(0x7FC00000, 0UL)]
	public static bool SingleToUnsignedLongHandlesFullRange(int bits, ulong expected)
	{
		var value = BitConverter.Int32BitsToSingle(bits);

		return (ulong)value == expected;
	}
}
