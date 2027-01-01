// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.Optimization;

public static class CompoundParameterInliningTests
{
	private struct Pair
	{
		public long First;
		public long Second;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static long ReadFirst(Pair value) => value.First;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static long ChangeFirst(Pair value)
	{
		value.First = 19;
		return value.First + value.Second;
	}

	[MosaUnitTest(0L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(0x1234567887654321L)]
	public static long ReadCompoundField(long value)
	{
		var pair = new Pair { First = value, Second = 7 };
		return ReadFirst(pair);
	}

	[MosaUnitTest(0L)]
	[MosaUnitTest(-1L)]
	[MosaUnitTest(0x1234567887654321L)]
	public static bool CompoundArgumentIsCopied(long value)
	{
		var pair = new Pair { First = value, Second = 7 };
		return ChangeFirst(pair) == 26 && pair.First == value && pair.Second == 7;
	}
}
