// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Other;

public static class LogicalShift64RegressionTests
{
	[MosaUnitTest(0x123456789ABCDEF0ul, 0)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 1)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 31)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 32)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 33)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 63)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 64)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 65)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 128)]
	[MosaUnitTest(0x123456789ABCDEF0ul, 256)]
	[MosaUnitTest(0x8000000000000000ul, -1)]
	[MosaUnitTest(0xFFFFFFFF00000000ul, -32)]
	public static ulong VariableShiftRight(ulong value, int count) => value >> count;
}
