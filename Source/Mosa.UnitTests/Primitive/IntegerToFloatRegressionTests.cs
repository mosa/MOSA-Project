// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Primitive;

public static class IntegerToFloatRegressionTests
{
	[MosaUnitTest(0)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	[MosaUnitTest(16777217)]
	public static float Signed32ToSingle(int value) => value;

	[MosaUnitTest(0)]
	[MosaUnitTest(-1)]
	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(int.MaxValue)]
	public static double Signed32ToDouble(int value) => value;
}
