// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System;

internal static class MathF
{
	[Plug("System.MathF::Log")]
	internal static float Log(float s)
	{
		throw new NotImplementedException("MathF.Log is not implemented.");
	}

	[Plug("System.MathF::FMod")]
	internal static float FMod(float x, float y)
	{
		return x % y;
	}

	[Plug("System.MathF::ModF")]
	internal static unsafe float ModF(float x, float* intptr)
	{
		throw new NotImplementedException("MathF.ModF is not implemented.");
	}
}
