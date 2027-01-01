// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Mosa.Runtime.ARM32.Math;

internal static class FloatingPoint
{
	[StructLayout(LayoutKind.Explicit)]
	private struct DoubleBits
	{
		[FieldOffset(0)] public double Value;
		[FieldOffset(0)] public ulong Bits;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct FloatBits
	{
		[FieldOffset(0)] public float Value;
		[FieldOffset(0)] public uint Bits;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct IntegerWords
	{
		[FieldOffset(0)] public long Value;
		[FieldOffset(0)] public uint Low;
		[FieldOffset(4)] public uint High;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static float I64ToR4(long value)
	{
		var words = new IntegerWords { Value = value };
		var negative = (words.High & 0x80000000u) != 0;
		var low = words.Low;
		var high = words.High;
		if (negative)
		{
			low = unchecked(~low + 1);
			high = unchecked(~high + (low == 0 ? 1u : 0u));
		}

		if (high == 0 && low == 0)
			return 0;

		var exponent = 23;
		var guard = false;
		var sticky = false;
		while (high != 0 || low > 0xFFFFFFu)
		{
			sticky |= guard;
			guard = (low & 1) != 0;
			low = (low >> 1) | (high << 31);
			high >>= 1;
			exponent++;
		}

		if (guard && (sticky || (low & 1) != 0))
			low++;
		if (low == 0x1000000u)
		{
			low >>= 1;
			exponent++;
		}
		while (low < 0x800000u)
		{
			low <<= 1;
			exponent--;
		}

		var bits = ((uint)(exponent + 127) << 23) | (low & 0x7FFFFFu);
		if (negative)
			bits |= 0x80000000u;
		return new FloatBits { Bits = bits }.Value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static long R4ToI64(float value) => R8ToI64(value);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static ulong R4ToU64(float value) => R8ToU64(value);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static long R8ToI64(double value)
	{
		var bits = new DoubleBits { Value = value }.Bits;
		var exponent = (int)((bits >> 52) & 0x7FF) - 1023;
		var negative = (bits >> 63) != 0;

		if (exponent < 0 || (exponent == 1024 && (bits & 0x000FFFFFFFFFFFFF) != 0))
			return 0;
		if (exponent > 63)
			return negative ? long.MinValue : long.MaxValue;

		var mantissa = (bits & 0x000FFFFFFFFFFFFF) | (1UL << 52);
		var shift = exponent - 52;
		var magnitude = shift < 0 ? mantissa >> -shift : mantissa << shift;
		var result = unchecked((long)magnitude);
		return negative ? unchecked(-result) : result;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static ulong R8ToU64(double value)
	{
		var bits = new DoubleBits { Value = value }.Bits;
		var exponent = (int)((bits >> 52) & 0x7FF) - 1023;

		if ((bits >> 63) != 0 || exponent < 0 || (exponent == 1024 && (bits & 0x000FFFFFFFFFFFFF) != 0))
			return 0;
		if (exponent > 63)
			return ulong.MaxValue;

		var mantissa = (bits & 0x000FFFFFFFFFFFFF) | (1UL << 52);
		var shift = exponent - 52;
		return shift < 0 ? mantissa >> -shift : mantissa << shift;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static double FloatToDouble(float f)
	{
		// TODO
		return 0.0f;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static float DoubleToFloat(double d)
	{
		// TODO
		return 0.0f;
	}

	public static uint BitCopyFloatR4ToInt32(float f)
	{
		// TODO
		return 0;
	}

	public static uint BitCopyInt32ToFloatR4(float f)
	{
		// TODO
		return 0;
	}
}
