// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Primitive;

public static class StringSubstringTests
{
	[MosaUnitTest]
	public static int SubstringLength() => "abcdef".Substring(2, 3).Length;

	[MosaUnitTest]
	public static char SubstringFirstCharacter() => "abcdef".Substring(2, 3)[0];

	[MosaUnitTest]
	public static char SubstringLastCharacter() => "abcdef".Substring(2, 3)[2];

	[MosaUnitTest]
	public static bool SubstringZeroStart() => "abcdef".Substring(0).Equals("abcdef");

	[MosaUnitTest]
	public static bool SubstringEmptyAtEnd() => "abcdef".Substring(6).Equals("");

	[MosaUnitTest]
	public static bool SubstringUnicode() => "a\u03A9\u4E2Db".Substring(1, 2).Equals("\u03A9\u4E2D");
}
