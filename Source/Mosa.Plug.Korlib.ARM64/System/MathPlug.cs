// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.ARM64;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.ARM64;

internal static class MathPlug
{
	[Plug("System.Math::Ceiling")]
	internal static double Ceiling(double value) => -Native.Frintm(-value);

	[Plug("System.MathF::Ceiling")]
	internal static float Ceiling(float value) => -Native.Frintm(-value);

	[Plug("System.Math::Sqrt")]
	internal static double Sqrt(double value) => Native.SquareRoot(value);

	[Plug("System.MathF::Sqrt")]
	internal static float Sqrt(float value) => Native.SquareRoot(value);

	[Plug("System.Math::Floor")]
	internal static double Floor(double value) => Native.Frintm(value);

	[Plug("System.MathF::Floor")]
	internal static float Floor(float value) => Native.Frintm(value);
}
