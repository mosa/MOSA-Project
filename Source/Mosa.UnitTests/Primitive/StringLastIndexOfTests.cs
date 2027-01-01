// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Primitive;

public static class StringLastIndexOfTests
{
	[MosaUnitTest]
	public static bool LastIndexOfCharacter()
	{
		var value = "TEST.TXT";
		return value.LastIndexOf('.') == 4
			&& value.LastIndexOf('T') == 7
			&& value.LastIndexOf('Q') == -1
			&& "".LastIndexOf('X') == -1;
	}

	[MosaUnitTest]
	public static bool LastIndexOfCharacterRanges()
	{
		var value = "abacada";
		return value.LastIndexOf('a', 5) == 4
			&& value.LastIndexOf('a', 3, 3) == 2
			&& value.LastIndexOf('a', 3, 1) == -1
			&& value.LastIndexOf('a', 3, 0) == -1
			&& value.LastIndexOf('a', 0, 1) == 0;
	}
}
