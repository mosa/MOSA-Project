// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.Optimization;

public static class SignedMagicDivisionTests
{
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MinValue + 1)]
	[MosaUnitTest(-101)]
	[MosaUnitTest(-11)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(11)]
	[MosaUnitTest(101)]
	[MosaUnitTest(int.MaxValue)]
	public static bool Quotients(int input)
	{
		var value = unchecked((uint)input);

		for (var index = 0; index < 256; index++)
		{
			var signed = unchecked((int)value);

			if (By3(signed) != Divide(signed, 3)
				|| ByNegative3(signed) != Divide(signed, -3)
				|| By7(signed) != Divide(signed, 7)
				|| ByNegative7(signed) != Divide(signed, -7)
				|| By10(signed) != Divide(signed, 10)
				|| ByNegative10(signed) != Divide(signed, -10)
				|| ByNegative8(signed) != Divide(signed, -8))
				return false;

			value = unchecked(value * 1664525u + 1013904223u);
		}

		return true;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int By3(int value) => value / 3;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int ByNegative3(int value) => value / -3;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int By7(int value) => value / 7;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int ByNegative7(int value) => value / -7;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int By10(int value) => value / 10;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int ByNegative10(int value) => value / -10;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int ByNegative8(int value) => value / -8;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Divide(int value, int divisor) => value / divisor;
}
