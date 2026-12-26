// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.ARM32;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.ARM32;

internal static class Math
{
	//[Plug("System.Math::Abs")]
	//internal static double Abs(double value)
	//{
	//	return 0; // TODO
	//}

	//[Plug("System.Math::Abs")]
	//internal static float Abs(float value)
	//{
	//	return 0; // TODO
	//}

	[Plug("System.Math::Sqrt")]
	internal static double Sqrt(double d)
	{
		return Native.SquareRoot(d);
	}

	[Plug("System.Math::Ceiling")]
	internal static double Ceiling(double d)
	{
		throw new NotImplementedException("ARM32 Math.Ceiling is not implemented.");
	}

	[Plug("System.Math::Floor")]
	internal static double Floor(double d)
	{
		throw new NotImplementedException("ARM32 Math.Floor is not implemented.");
	}

	//[Plug("System.Math::Log")]
	//internal static double Log(double d)
	//{
	//	return 0; // TODO
	//}

	//[Plug("System.Math::FMod")]
	//internal static double FMod(double x, double y)
	//{
	//	return 0; // TODO
	//}

	//[Plug("System.Math::ModF")]
	//internal static unsafe double ModF(double x, double* intptr)
	//{
	//	return 0; // TODO
	//}
}
