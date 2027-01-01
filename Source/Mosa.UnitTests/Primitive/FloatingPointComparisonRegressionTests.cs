// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Primitive;

public static class FloatingPointComparisonRegressionTests
{
	[MosaUnitTest(Series = "R4R4")]
	public static int CompareSingle(float left, float right)
	{
		return (left == right ? 1 : 0)
			| (left != right ? 2 : 0)
			| (left < right ? 4 : 0)
			| (left <= right ? 8 : 0)
			| (left > right ? 16 : 0)
			| (left >= right ? 32 : 0);
	}

	[MosaUnitTest(Series = "R8R8")]
	public static int CompareDouble(double left, double right)
	{
		return (left == right ? 1 : 0)
			| (left != right ? 2 : 0)
			| (left < right ? 4 : 0)
			| (left <= right ? 8 : 0)
			| (left > right ? 16 : 0)
			| (left >= right ? 32 : 0);
	}
}
