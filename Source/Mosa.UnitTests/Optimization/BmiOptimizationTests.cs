// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Optimization;

public static class BmiOptimizationTests
{
	[MosaUnitTest(0, 0)]
	[MosaUnitTest(-1, int.MinValue)]
	[MosaUnitTest(int.MaxValue, 0x55555555)]
	public static int AndNot32(int a, int b) => ~a & b;

	[MosaUnitTest(0L, 0L)]
	[MosaUnitTest(-1L, long.MinValue)]
	[MosaUnitTest(long.MaxValue, 0x5555555555555555L)]
	public static long AndNot64(long a, long b) => ~a & b;

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static int IsolateLowest32(int value) => value & -value;

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static int ResetLowest32(int value) => value & (value - 1);

	[MosaUnitTest(0L)]
	[MosaUnitTest(1L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(long.MaxValue)]
	[MosaUnitTest(0x0000000100000000L)]
	[MosaUnitTest(0x0000000100000001L)]
	[MosaUnitTest(0x7FFFFFFF00000000L)]
	[MosaUnitTest(0x7FFFFFFF00000002L)]
	public static long IsolateLowest64(long value) => value & -value;

	[MosaUnitTest(0L)]
	[MosaUnitTest(1L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(long.MaxValue)]
	public static long ResetLowest64(long value) => value & (value - 1);

	[MosaUnitTest(0u, 0)]
	[MosaUnitTest(uint.MaxValue, 0)]
	[MosaUnitTest(uint.MaxValue, 31)]
	[MosaUnitTest(0x87654321u, 32)]
	[MosaUnitTest(0x87654321u, 37)]
	[MosaUnitTest(0x87654321u, -1)]
	public static uint Extract32(uint value, int count) => (value >> count) & 255;

	[MosaUnitTest(0ul, 0)]
	[MosaUnitTest(ulong.MaxValue, 0)]
	[MosaUnitTest(ulong.MaxValue, 63)]
	[MosaUnitTest(0x876543210FEDCBA9ul, 64)]
	[MosaUnitTest(0x876543210FEDCBA9ul, 69)]
	[MosaUnitTest(0x876543210FEDCBA9ul, -1)]
	public static ulong Extract64(ulong value, int count) => (value >> count) & 65535;
}
