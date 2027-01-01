// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests.Primitive;

public static class FloatingRemainderRegressionTests
{
	[MosaUnitTest(-5d, 3d)]
	[MosaUnitTest(5d, -3d)]
	[MosaUnitTest(6d, 3d)]
	[MosaUnitTest(double.MinValue, double.MinValue)]
	[MosaUnitTest(double.MaxValue, double.MaxValue)]
	[MosaUnitTest(1d, double.PositiveInfinity)]
	[MosaUnitTest(double.Epsilon, double.Epsilon)]
	public static long DoubleBits(double left, double right) => BitConverter.DoubleToInt64Bits(left % right);

	[MosaUnitTest(double.NegativeInfinity, double.NaN)]
	[MosaUnitTest(1d, 0d)]
	public static bool DoubleIsNaN(double left, double right) => double.IsNaN(left % right);

	[MosaUnitTest(-5f, 3f)]
	[MosaUnitTest(5f, -3f)]
	[MosaUnitTest(6f, 3f)]
	[MosaUnitTest(float.MinValue, float.MinValue)]
	[MosaUnitTest(float.MaxValue, float.MaxValue)]
	[MosaUnitTest(float.Epsilon, float.Epsilon)]
	public static int SingleBits(float left, float right) => BitConverter.SingleToInt32Bits(left % right);

	[MosaUnitTest(1f, 0f)]
	public static bool SingleIsNaN(float left, float right) => float.IsNaN(left % right);

	[MosaUnitTest(5d)]
	[MosaUnitTest(-5d)]
	[MosaUnitTest(0d)]
	[MosaUnitTest(-0d)]
	public static double DoubleConstantFirst(double value) => 0d - value;

	[MosaUnitTest(5f)]
	[MosaUnitTest(-5f)]
	[MosaUnitTest(0f)]
	[MosaUnitTest(-0f)]
	public static float SingleConstantFirst(float value) => 0f - value;

	[MosaUnitTest(0d)]
	[MosaUnitTest(-0d)]
	public static long DoubleNegateBits(double value) => BitConverter.DoubleToInt64Bits(-value);

	[MosaUnitTest(0f)]
	[MosaUnitTest(-0f)]
	public static int SingleNegateBits(float value) => BitConverter.SingleToInt32Bits(-value);
}
