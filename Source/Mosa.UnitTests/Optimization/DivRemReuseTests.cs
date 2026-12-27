// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.Optimization;

public static class DivRemReuseTests
{
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MinValue + 1)]
	[MosaUnitTest(-101)]
	[MosaUnitTest(-11)]
	[MosaUnitTest(-10)]
	[MosaUnitTest(-9)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(9)]
	[MosaUnitTest(10)]
	[MosaUnitTest(11)]
	[MosaUnitTest(int.MaxValue)]
	public static int Signed(int value)
	{
		var quotient = value / 10;
		var remainder = value % 10;

		return unchecked(quotient * 31 + remainder);
	}

	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(-101)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(101)]
	[MosaUnitTest(int.MaxValue)]
	public static int SignedNegativeDivisor(int value)
	{
		var quotient = value / -10;
		var remainder = value % -10;

		return unchecked(quotient * 31 + remainder);
	}

	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(-101)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(101)]
	[MosaUnitTest(int.MaxValue)]
	public static int SignedBySeven(int value)
	{
		var quotient = value / 7;
		var remainder = value % 7;

		return unchecked(quotient * 31 + remainder);
	}

	[MosaUnitTest(0u)]
	[MosaUnitTest(1u)]
	[MosaUnitTest(9u)]
	[MosaUnitTest(10u)]
	[MosaUnitTest(11u)]
	[MosaUnitTest(0x7fffffffu)]
	[MosaUnitTest(0x80000000u)]
	[MosaUnitTest(uint.MaxValue)]
	public static uint Unsigned(uint value)
	{
		var quotient = value / 10u;
		var remainder = value % 10u;

		return unchecked(quotient * 31u + remainder);
	}

	[MosaUnitTest]
	public static bool RandomizedCrossCheck()
	{
		var value = 0xDEADBEEFu;

		for (var index = 0; index < 4096; index++)
		{
			value ^= value << 13;
			value ^= value >> 17;
			value ^= value << 5;
			var signed = unchecked((int)value);

			if (Signed(signed) != RuntimeSigned(signed, 10)
				|| SignedNegativeDivisor(signed) != RuntimeSigned(signed, -10)
				|| SignedBySeven(signed) != RuntimeSigned(signed, 7)
				|| Unsigned(value) != RuntimeUnsigned(value, 10))
				return false;
		}

		return true;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int RuntimeSigned(int value, int divisor) => unchecked(value / divisor * 31 + value % divisor);

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint RuntimeUnsigned(uint value, uint divisor) => unchecked(value / divisor * 31u + value % divisor);
}
