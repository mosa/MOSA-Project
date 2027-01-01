// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

namespace Mosa.Plug.Korlib.System.RISCV64;

internal static class MathPlug
{
	private const double DoubleIntegerLimit = 4503599627370496d; // 2^52
	private const float SingleIntegerLimit = 8388608f; // 2^23

	[Plug("System.Math::Sqrt")]
	internal static double Sqrt(double value) => Native.FSqrt(value);

	[Plug("System.MathF::Sqrt")]
	internal static float Sqrt(float value) => Native.FSqrt(value);

	[Plug("System.Math::Floor")]
	internal static double Floor(double value) => Round(value, false);

	[Plug("System.Math::Ceiling")]
	internal static double Ceiling(double value) => Round(value, true);

	[Plug("System.MathF::Floor")]
	internal static float Floor(float value) => Round(value, false);

	[Plug("System.MathF::Ceiling")]
	internal static float Ceiling(float value) => Round(value, true);

	private static double Round(double value, bool ceiling)
	{
		if (double.IsNaN(value) || double.IsInfinity(value) || value == 0d || value >= DoubleIntegerLimit || value <= -DoubleIntegerLimit)
			return value;
		var truncated = (double)(long)value;
		if (truncated == value)
			return value;
		if (ceiling && value < 0d && truncated == 0d)
			return -0d;
		return value < 0d ? truncated - (ceiling ? 0d : 1d) : truncated + (ceiling ? 1d : 0d);
	}

	private static float Round(float value, bool ceiling)
	{
		if (float.IsNaN(value) || float.IsInfinity(value) || value == 0f || value >= SingleIntegerLimit || value <= -SingleIntegerLimit)
			return value;
		var truncated = (float)(long)value;
		if (truncated == value)
			return value;
		if (ceiling && value < 0f && truncated == 0f)
			return -0f;
		return value < 0f ? truncated - (ceiling ? 0f : 1f) : truncated + (ceiling ? 1f : 0f);
	}
}
