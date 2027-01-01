// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Mosa.Runtime.ARM32.Math;

internal static class Integer
{
	[StructLayout(LayoutKind.Explicit)]
	private struct Words
	{
		[FieldOffset(0)] public long Value;
		[FieldOffset(0)] public uint Low;
		[FieldOffset(4)] public int High;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static long ShiftLeft(long value, int amount)
	{
		amount &= 63;
		if (amount == 0)
			return value;

		var input = new Words { Value = value };
		var result = new Words();
		if (amount < 32)
		{
			result.Low = input.Low << amount;
			result.High = (input.High << amount) | (int)(input.Low >> (32 - amount));
		}
		else
		{
			result.High = (int)(input.Low << (amount - 32));
		}

		return result.Value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static long ShiftRight(long value, int amount)
	{
		amount &= 63;
		if (amount == 0)
			return value;

		var input = new Words { Value = value };
		var result = new Words();
		if (amount < 32)
		{
			result.Low = (input.Low >> amount) | ((uint)input.High << (32 - amount));
			result.High = input.High >> amount;
		}
		else
		{
			result.Low = (uint)(input.High >> (amount - 32));
			result.High = input.High >> 31;
		}

		return result.Value;
	}
}
