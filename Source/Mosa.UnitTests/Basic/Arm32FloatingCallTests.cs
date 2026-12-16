// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.Basic;

public static class Arm32FloatingCallTests
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static float Identity(float value) => value;

	[MosaUnitTest]
	public static bool SingleIdentity() => Identity(1.5f) == 1.5f;

	[MosaUnitTest(1.5f)]
	[MosaUnitTest(-2.25f)]
	public static float SingleReturn(float value) => value;

	[MosaUnitTest(1.5)]
	[MosaUnitTest(-2.25)]
	public static double DoubleReturn(double value) => value;

	[MosaUnitTest(2.5f, 2.5f)]
	[MosaUnitTest(1.5f, 2.5f)]
	[MosaUnitTest(float.NaN, 2.5f)]
	public static bool SingleEquals(float a, float b) => a == b;

	[MosaUnitTest(2.5, 2.5)]
	[MosaUnitTest(1.5, 2.5)]
	[MosaUnitTest(double.NaN, 2.5)]
	public static bool DoubleEquals(double a, double b) => a == b;

	[MosaUnitTest(1, 2.5, 3.25f, 4L, 5)]
	public static double Mixed(int a, double b, float c, long d, int e) => a == 1 && b == 2.5 && c == 3.25f && d == 4 && e == 5 ? b : -1;
}
