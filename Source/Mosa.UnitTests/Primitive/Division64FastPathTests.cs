// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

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
	[MosaUnitTest(1UL)]
	[MosaUnitTest(999999UL)]
	[MosaUnitTest(1000000UL)]
	[MosaUnitTest(1000001UL)]
	[MosaUnitTest(4294967295UL)]
	[MosaUnitTest(4294967296UL)]
	[MosaUnitTest(0x8000000000000000UL)]
	[MosaUnitTest(0xfffffffeffffffffUL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static ulong UnsignedQuotientByMillion(ulong dividend) => dividend / 1000000UL;

	[MosaUnitTest(0UL)]
	[MosaUnitTest(999999UL)]
	[MosaUnitTest(1000000UL)]
	[MosaUnitTest(1000001UL)]
	[MosaUnitTest(4294967296UL)]
	[MosaUnitTest(0x8000000000000000UL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static ulong UnsignedRemainderByMillion(ulong dividend) => dividend % 1000000UL;

	[MosaUnitTest(0UL)]
	[MosaUnitTest(6UL)]
	[MosaUnitTest(7UL)]
	[MosaUnitTest(8UL)]
	[MosaUnitTest(ulong.MaxValue)]
	public static ulong UnsignedRemainderBy7(ulong dividend) => dividend % 7UL;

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

	[MosaUnitTest]
	public static bool ConstantDivisionCrossCheck()
	{
		var value = 0xDEADBEEF12345678UL;

		for (var index = 0; index < 512; index++)
		{
			value ^= value << 13;
			value ^= value >> 7;
			value ^= value << 17;

			if (UnsignedQuotientByMillion(value) != RuntimeQuotient(value, 1000000UL)
				|| UnsignedQuotientBy7(value) != RuntimeQuotient(value, 7UL)
				|| UnsignedRemainderByMillion(value) != RuntimeRemainder(value, 1000000UL)
				|| UnsignedRemainderBy7(value) != RuntimeRemainder(value, 7UL))
				return false;
		}

		return true;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static ulong RuntimeQuotient(ulong value, ulong divisor) => value / divisor;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static ulong RuntimeRemainder(ulong value, ulong divisor) => value % divisor;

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
