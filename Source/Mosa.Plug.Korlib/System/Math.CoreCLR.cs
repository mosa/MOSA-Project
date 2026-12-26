// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.InteropServices;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System;

internal static class Math
{
	[StructLayout(LayoutKind.Explicit)]
	private struct DoubleBits
	{
		[FieldOffset(0)] public double Value;
		[FieldOffset(0)] public ulong Bits;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct SingleBits
	{
		[FieldOffset(0)] public float Value;
		[FieldOffset(0)] public uint Bits;
	}

	[Plug("System.Math::Abs")]
	internal static double Abs(double value)
	{
		var bits = new DoubleBits { Value = value };
		bits.Bits &= 0x7FFFFFFFFFFFFFFFul;
		return bits.Value;
	}

	[Plug("System.Math::Abs")]
	internal static float Abs(float value)
	{
		var bits = new SingleBits { Value = value };
		bits.Bits &= 0x7FFFFFFFu;
		return bits.Value;
	}

	[Plug("System.Math::Log")]
	internal static double Log(double d)
	{
		throw new NotImplementedException("Math.Log is not implemented.");
	}

	[Plug("System.Math::FMod")]
	internal static double FMod(double x, double y)
	{
		return x % y;
	}

	[Plug("System.Math::ModF")]
	internal static unsafe double ModF(double x, double* intptr)
	{
		throw new NotImplementedException("Math.ModF is not implemented.");
	}
}
