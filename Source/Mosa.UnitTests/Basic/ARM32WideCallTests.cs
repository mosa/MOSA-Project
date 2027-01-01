// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Basic;

public static class ARM32WideCallTests
{
	[MosaUnitTest(0x1234567887654321L)]
	[MosaUnitTest(long.MinValue)]
	public static long LongIdentity(long value) => value;

	[MosaUnitTest(1, 0x1234567887654321L, -2, 0x7654321012345678L, 3)]
	public static long MixedArguments(int a, long b, int c, long d, int e) => a + b - c + d + e;

	[MosaUnitTest(0x1234567812345678L, 2L, 3L, 4L, 5L)]
	public static long FiveWideArguments(long a, long b, long c, long d, long e) => a ^ b ^ c ^ d ^ e;

	[MosaUnitTest(1, 2, 3, 4, 5)]
	public static int FiveArguments(int a, int b, int c, int d, int e) => a + b * 2 + c * 3 + d * 4 + e * 5;

	[MosaUnitTest]
	public static void VoidResult() { }
}
