// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Optimization;

public static class WideImmediateTests
{
	[MosaUnitTest(Series = "I8")]
	public static long And(long value) => value & 0x7ff0000000000000L;

	[MosaUnitTest(Series = "I8")]
	public static long Or(long value) => value | 0x0010000000000000L;

	[MosaUnitTest(Series = "I8")]
	public static long Xor(long value) => value ^ 0x1234567887654321L;

	[MosaUnitTest(Series = "I8")]
	public static long Add(long value) => unchecked(value + 0x1234567800000000L);

	[MosaUnitTest(Series = "I8")]
	public static long Sub(long value) => unchecked(value - 0x1234567800000000L);

	[MosaUnitTest(Series = "I8")]
	public static long AddNegative(long value) => unchecked(value + -0x1234567800000000L);

	[MosaUnitTest(Series = "I8")]
	[MosaUnitTest(0x1234567800000000L)]
	[MosaUnitTest(0x1234567800000001L)]
	public static bool Equal(long value) => value == 0x1234567800000000L;

	[MosaUnitTest(Series = "I8")]
	[MosaUnitTest(-0x1234567800000001L)]
	[MosaUnitTest(-0x1234567800000000L)]
	[MosaUnitTest(-0x12345677ffffffffL)]
	public static bool Less(long value) => value < -0x1234567800000000L;
}
