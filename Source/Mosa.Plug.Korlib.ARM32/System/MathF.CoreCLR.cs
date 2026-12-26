// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.ARM32;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.ARM32;

internal static class MathF
{
	[Plug("System.MathF::Ceiling")]
	internal static float Ceiling(float s)
	{
		throw new NotImplementedException("ARM32 MathF.Ceiling is not implemented.");
	}

	[Plug("System.MathF::Sqrt")]
	internal static float Sqrt(float s)
	{
		return (float)Native.SquareRoot(s);
	}

	[Plug("System.MathF::Floor")]
	internal static float Floor(float s)
	{
		throw new NotImplementedException("ARM32 MathF.Floor is not implemented.");
	}

	//[Plug("System.MathF::Log")]
	//internal static float Log(float s)
	//{
	//	return 0; // TODO
	//}

	//[Plug("System.MathF::FMod")]
	//internal static float FMod(float x, float y)
	//{
	//	return 0; // TODO
	//}

	//[Plug("System.MathF::ModF")]
	//internal static unsafe float ModF(float x, float* intptr)
	//{
	//	return 0; // TODO
	//}
}
