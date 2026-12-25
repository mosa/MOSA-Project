// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.Optimization;

public static class ArithmeticFlagReferenceTests
{
	[MosaUnitTest(Series = "U8U8")]
	[MosaUnitTest(0x7FFFFFFFUL, 1UL)]
	[MosaUnitTest(0x80000000UL, 1UL)]
	[MosaUnitTest(0x80000000UL, 0xFFFFFFFFUL)]
	[MosaUnitTest(0xFFFFFFFFUL, 0x80000000UL)]
	[MosaUnitTest(0x7FFFFFFFUL, 2UL)]
	[MosaUnitTest(0x7FFFFFFFFFFFFFFFUL, 1UL)]
	[MosaUnitTest(0x8000000000000000UL, 1UL)]
	[MosaUnitTest(0x8000000000000000UL, 0xFFFFFFFFFFFFFFFFUL)]
	[MosaUnitTest(0xFFFFFFFFFFFFFFFFUL, 0x8000000000000000UL)]
	[MosaUnitTest(0x7FFFFFFFFFFFFFFFUL, 2UL)]
	public static uint Flags(ulong first, ulong second)
	{
		var a = (uint)first;
		var b = (uint)second;

		return AddCarry32(a, b) | (AddOverflow32(a, b) << 1)
			| (SubCarry32(a, b) << 2) | (SubOverflow32(a, b) << 3)
			| (MulCarry32(a, b) << 4) | (MulOverflow32(a, b) << 5)
			| (AddCarry64(first, second) << 6) | (AddOverflow64(first, second) << 7)
			| (SubCarry64(first, second) << 8) | (SubOverflow64(first, second) << 9)
			| (MulCarry64(first, second) << 10) | (MulOverflow64(first, second) << 11);
	}

	[MosaUnitTest(Series = "U8U8")]
	[MosaUnitTest(0x7FFFFFFFFFFFFFFFUL, 0x7FFFFFFFFFFFFFFFUL)]
	[MosaUnitTest(0x8000000000000000UL, 0xFFFFFFFFFFFFFFFFUL)]
	[MosaUnitTest(0xFEDCBA9876543210UL, 0xABCDEF0123456789UL)]
	public static ulong HighProduct(ulong first, ulong second) => UnsignedHigh64(first, second);

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static ulong UnsignedHigh64(ulong left, ulong right)
	{
		var lowLow = (ulong)(uint)left * (uint)right;
		var lowHigh = (ulong)(uint)left * (right >> 32);
		var highLow = (left >> 32) * (uint)right;
		var highHigh = (left >> 32) * (right >> 32);
		var middle = (lowLow >> 32) + (uint)lowHigh + (uint)highLow;

		return unchecked(highHigh + (lowHigh >> 32) + (highLow >> 32) + (middle >> 32));
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint AddCarry32(uint a, uint b) => (ulong)a + b > uint.MaxValue ? 1u : 0u;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint AddOverflow32(uint a, uint b)
	{
		var sum = (long)(int)a + (int)b;
		return sum < int.MinValue || sum > int.MaxValue ? 1u : 0u;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint SubCarry32(uint a, uint b) => a < b ? 1u : 0u;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint SubOverflow32(uint a, uint b)
	{
		var difference = (long)(int)a - (int)b;
		return difference < int.MinValue || difference > int.MaxValue ? 1u : 0u;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint MulCarry32(uint a, uint b) => (ulong)a * b > uint.MaxValue ? 1u : 0u;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint MulOverflow32(uint a, uint b)
	{
		var product = (long)(int)a * (int)b;
		return product < int.MinValue || product > int.MaxValue ? 1u : 0u;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint AddCarry64(ulong a, ulong b) => unchecked(a + b) < a ? 1u : 0u;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint AddOverflow64(ulong a, ulong b)
	{
		var sum = unchecked(a + b);
		return ((a ^ sum) & (b ^ sum) & 0x8000000000000000UL) != 0 ? 1u : 0u;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint SubCarry64(ulong a, ulong b) => a < b ? 1u : 0u;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint SubOverflow64(ulong a, ulong b)
	{
		var difference = unchecked(a - b);
		return ((a ^ b) & (a ^ difference) & 0x8000000000000000UL) != 0 ? 1u : 0u;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint MulCarry64(ulong a, ulong b) => a != 0 && unchecked(a * b) / a != b ? 1u : 0u;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint MulOverflow64(ulong a, ulong b)
	{
		var left = (long)a;
		var right = (long)b;

		if (left == 0 || right == 0)
			return 0;

		if (left == -1 && right == long.MinValue || right == -1 && left == long.MinValue)
			return 1;

		return unchecked(left * right) / left != right ? 1u : 0u;
	}
}
