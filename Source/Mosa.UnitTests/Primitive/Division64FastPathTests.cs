// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Primitive;

public static class Division64FastPathTests
{
	[MosaUnitTest(0L, 3L)]
	[MosaUnitTest(4294967295L, 65537L)]
	[MosaUnitTest(4294967296L, 3L)]
	[MosaUnitTest(9223372036854775807L, 4294967295L)]
	[MosaUnitTest(long.MinValue, 4294967295L)]
	[MosaUnitTest(long.MinValue, -2147483648L)]
	[MosaUnitTest(-4294967297L, 2147483648L)]
	[MosaUnitTest(4294967297L, -2147483648L)]
	[MosaUnitTest(4294967297L, 4294967296L)]
	public static long SignedQuotient(long dividend, long divisor) => dividend / divisor;

	[MosaUnitTest(0L, 3L)]
	[MosaUnitTest(4294967295L, 65537L)]
	[MosaUnitTest(4294967296L, 3L)]
	[MosaUnitTest(9223372036854775807L, 4294967295L)]
	[MosaUnitTest(long.MinValue, 4294967295L)]
	[MosaUnitTest(long.MinValue, -2147483648L)]
	[MosaUnitTest(-4294967297L, 2147483648L)]
	[MosaUnitTest(4294967297L, -2147483648L)]
	[MosaUnitTest(4294967297L, 4294967296L)]
	public static long SignedRemainder(long dividend, long divisor) => dividend % divisor;

	[MosaUnitTest(0UL)]
	[MosaUnitTest(99UL)]
	[MosaUnitTest(100UL)]
	[MosaUnitTest(62500000UL)]
	[MosaUnitTest(4294967296UL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static ulong UnsignedQuotientBy100(ulong dividend) => dividend / 100UL;

	[MosaUnitTest(0UL)]
	[MosaUnitTest(6UL)]
	[MosaUnitTest(7UL)]
	[MosaUnitTest(62500000UL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static ulong UnsignedQuotientBy7(ulong dividend) => dividend / 7UL;

	[MosaUnitTest(0UL)]
	[MosaUnitTest(4294967295UL)]
	[MosaUnitTest(4294967297UL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static ulong UnsignedQuotientByLargeConstant(ulong dividend) => dividend / 4294967297UL;

	[MosaUnitTest(0UL, 3UL)]
	[MosaUnitTest(4294967295UL, 65537UL)]
	[MosaUnitTest(4294967296UL, 3UL)]
	[MosaUnitTest(ulong.MaxValue, 4294967295UL)]
	[MosaUnitTest(ulong.MaxValue, 2147483648UL)]
	[MosaUnitTest(0xfffffffeffffffffUL, 4294967295UL)]
	[MosaUnitTest(0x8000000000000000UL, 4294967295UL)]
	[MosaUnitTest(4294967297UL, 4294967296UL)]
	public static ulong UnsignedQuotient(ulong dividend, ulong divisor) => dividend / divisor;

	[MosaUnitTest(0UL, 3UL)]
	[MosaUnitTest(4294967295UL, 65537UL)]
	[MosaUnitTest(4294967296UL, 3UL)]
	[MosaUnitTest(ulong.MaxValue, 4294967295UL)]
	[MosaUnitTest(ulong.MaxValue, 2147483648UL)]
	[MosaUnitTest(0xfffffffeffffffffUL, 4294967295UL)]
	[MosaUnitTest(0x8000000000000000UL, 4294967295UL)]
	[MosaUnitTest(4294967297UL, 4294967296UL)]
	public static ulong UnsignedRemainder(ulong dividend, ulong divisor) => dividend % divisor;
}
