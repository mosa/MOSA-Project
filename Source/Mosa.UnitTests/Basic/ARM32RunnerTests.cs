// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Basic;

public static class ARM32RunnerTests
{
	[MosaUnitTest]
	public static int NoArguments() => -1234567;

	[MosaUnitTest(-1)]
	[MosaUnitTest(0)]
	[MosaUnitTest(int.MaxValue)]
	public static int OneArgument(int value) => value ^ 0x12345678;

	[MosaUnitTest(-12, 34)]
	[MosaUnitTest(int.MinValue, int.MaxValue)]
	public static int TwoArguments(int a, int b) => a - b;

	[MosaUnitTest(1, -2, 3)]
	public static bool ThreeArguments(int a, int b, int c) => a == 1 && b == -2 && c == 3;

	[MosaUnitTest(1, -2, 3, 4)]
	[MosaUnitTest(int.MinValue, int.MaxValue, -1, 0)]
	public static int FourArguments(int a, int b, int c, int d) => a + b * 3 + c * 5 + d * 7;

	[MosaUnitTest(sbyte.MinValue)]
	[MosaUnitTest(sbyte.MaxValue)]
	public static sbyte SignedByte(sbyte value) => value;

	[MosaUnitTest(byte.MinValue)]
	[MosaUnitTest(byte.MaxValue)]
	public static byte UnsignedByte(byte value) => value;

	[MosaUnitTest(short.MinValue)]
	[MosaUnitTest(short.MaxValue)]
	public static short SignedShort(short value) => value;

	[MosaUnitTest(ushort.MinValue)]
	[MosaUnitTest(ushort.MaxValue)]
	public static ushort UnsignedShort(ushort value) => value;

	[MosaUnitTest(uint.MinValue)]
	[MosaUnitTest(uint.MaxValue)]
	public static uint UnsignedInteger(uint value) => value;

	[MosaUnitTest('\0')]
	[MosaUnitTest('\uffff')]
	public static char Character(char value) => value;

	[MosaUnitTest(false)]
	[MosaUnitTest(true)]
	public static bool Boolean(bool value) => value;
}
