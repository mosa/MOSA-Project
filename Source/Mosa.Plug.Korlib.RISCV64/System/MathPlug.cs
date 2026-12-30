// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

namespace Mosa.Plug.Korlib.System.RISCV64;

internal static class MathPlug
{
	[Plug("System.Math::Sqrt")]
	internal static double Sqrt(double value) => Native.FSqrt(value);

	[Plug("System.MathF::Sqrt")]
	internal static float Sqrt(float value) => Native.FSqrt(value);
}
