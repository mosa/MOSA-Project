// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests;

public static class MathAbsPlugTests
{
	[MosaUnitTest(-12.5)]
	[MosaUnitTest(0.0)]
	[MosaUnitTest(9.25)]
	public static double DoubleMagnitude(double value) => Math.Abs(value);

	[MosaUnitTest(-12.5f)]
	[MosaUnitTest(0f)]
	[MosaUnitTest(9.25f)]
	public static float SingleMagnitude(float value) => Math.Abs(value);

	[MosaUnitTest]
	public static bool SpecialValues()
	{
		var negativeZero = -1.0 / double.PositiveInfinity;
		var negativeZeroF = -1f / float.PositiveInfinity;
		return 1.0 / Math.Abs(negativeZero) == double.PositiveInfinity
			&& 1f / Math.Abs(negativeZeroF) == float.PositiveInfinity
			&& Math.Abs(double.NegativeInfinity) == double.PositiveInfinity
			&& Math.Abs(float.NegativeInfinity) == float.PositiveInfinity
			&& double.IsNaN(Math.Abs(double.NaN))
			&& float.IsNaN(Math.Abs(float.NaN));
	}
}
