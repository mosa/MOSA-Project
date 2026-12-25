// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Basic;

public static class ExtendedParameterLoadTests
{
	[MosaUnitTest(-128L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(0L)]
	[MosaUnitTest(127L)]
	public static long SignedByte(long value) => value;

	[MosaUnitTest(-32768L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(0L)]
	[MosaUnitTest(32767L)]
	public static long SignedShort(long value) => value;

	[MosaUnitTest(-2147483648L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(0L)]
	[MosaUnitTest(2147483647L)]
	public static long SignedInt(long value) => value;

	[MosaUnitTest(0L)]
	[MosaUnitTest(127L)]
	[MosaUnitTest(128L)]
	[MosaUnitTest(255L)]
	public static long UnsignedByte(long value) => value;

	[MosaUnitTest(0L)]
	[MosaUnitTest(32767L)]
	[MosaUnitTest(32768L)]
	[MosaUnitTest(65535L)]
	public static long UnsignedShort(long value) => value;

	[MosaUnitTest(0L)]
	[MosaUnitTest(2147483647L)]
	[MosaUnitTest(2147483648L)]
	[MosaUnitTest(4294967295L)]
	public static long UnsignedInt(long value) => value;
}
