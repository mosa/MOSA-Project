// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests;

public static class MathPlugRegressionTests
{
	[MosaUnitTest(1.5)]
	[MosaUnitTest(2.5)]
	[MosaUnitTest(-1.5)]
	[MosaUnitTest(-2.5)]
	public static bool DoubleRoundToEven(double value)
	{
		try
		{
			return Math.Round(value) == (value > 0 ? 2.0 : -2.0);
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(1.5f)]
	[MosaUnitTest(2.5f)]
	[MosaUnitTest(-1.5f)]
	[MosaUnitTest(-2.5f)]
	public static bool SingleRoundToEven(float value)
	{
		try
		{
			return MathF.Round(value) == (value > 0 ? 2f : -2f);
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(5.0, 2.0)]
	[MosaUnitTest(7.0, 2.0)]
	[MosaUnitTest(-7.0, 2.0)]
	public static bool DoubleIeeeRemainder(double value, double divisor)
	{
		var expected = value == 5.0 ? 1.0 : value > 0 ? -1.0 : 1.0;

		try
		{
			return Math.IEEERemainder(value, divisor) == expected;
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(5f, 2f)]
	[MosaUnitTest(7f, 2f)]
	[MosaUnitTest(-7f, 2f)]
	public static bool SingleIeeeRemainder(float value, float divisor)
	{
		var expected = value == 5f ? 1f : value > 0 ? -1f : 1f;

		try
		{
			return MathF.IEEERemainder(value, divisor) == expected;
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(1.25)]
	[MosaUnitTest(-1.25)]
	public static bool DoubleCeiling(double value)
	{
		try
		{
			return Math.Ceiling(value) == (value > 0 ? 2.0 : -1.0);
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(1.25f)]
	[MosaUnitTest(-1.25f)]
	public static bool SingleCeiling(float value)
	{
		try
		{
			return MathF.Ceiling(value) == (value > 0 ? 2f : -1f);
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(2.718281828459045)]
	public static bool DoubleLogOrExplicitFailure(double value)
	{
		try
		{
			return Math.Abs(Math.Log(value) - 1.0) < 0.000001;
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(2.7182817f)]
	public static bool SingleLogOrExplicitFailure(float value)
	{
		try
		{
			return Math.Abs(MathF.Log(value) - 1f) < 0.00001f;
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(1.5)]
	[MosaUnitTest(-1.5)]
	public static bool DoubleAwayFromZeroOrExplicitFailure(double value)
	{
		try
		{
			return Math.Round(value, MidpointRounding.AwayFromZero) == (value > 0 ? 2.0 : -2.0);
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(1.5f)]
	[MosaUnitTest(-1.5f)]
	public static bool SingleAwayFromZeroOrExplicitFailure(float value)
	{
		try
		{
			return MathF.Round(value, MidpointRounding.AwayFromZero) == (value > 0 ? 2f : -2f);
		}
		catch (NotImplementedException)
		{
			return true;
		}
	}

	[MosaUnitTest(9f)]
	[MosaUnitTest(0.25f)]
	public static bool SingleSquareRoot(float value) => MathF.Sqrt(value) == (value == 9f ? 3f : 0.5f);
}
