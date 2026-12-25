// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests.Primitive;

public static class BitCopyRegressionTests
{
	[MosaUnitTest(0)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(0x3F800000)]
	[MosaUnitTest(0x40490FDB)]
	[MosaUnitTest(1)]
	public static float Int32BitsToSingle(int value) => BitConverter.Int32BitsToSingle(value);

	[MosaUnitTest(0L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(0x3FF0000000000000L)]
	[MosaUnitTest(0x400921FB54442D18L)]
	[MosaUnitTest(1L)]
	public static double Int64BitsToDouble(long value) => BitConverter.Int64BitsToDouble(value);

	[MosaUnitTest(0)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(0x3F800000)]
	[MosaUnitTest(unchecked((int)0xBF800001))]
	[MosaUnitTest(0x7FC12345)]
	public static int SingleRoundTrip(int value) => BitConverter.SingleToInt32Bits(BitConverter.Int32BitsToSingle(value));

	[MosaUnitTest(0L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(0x3FF0000000000001L)]
	[MosaUnitTest(unchecked((long)0xBFF123456789ABCDUL))]
	[MosaUnitTest(0x7FF8123456789ABCL)]
	public static long DoubleRoundTrip(long value) => BitConverter.DoubleToInt64Bits(BitConverter.Int64BitsToDouble(value));
}
