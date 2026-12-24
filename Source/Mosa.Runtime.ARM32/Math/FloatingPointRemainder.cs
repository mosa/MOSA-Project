// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

namespace Mosa.Runtime.ARM32.Math;

internal static class FloatingPointRemainder
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static float RemR4(float numerator, float denominator)
	{
		return (float)RemR8(numerator, denominator);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static double RemR8(double numerator, double denominator)
	{
		if (double.IsNaN(numerator) || double.IsNaN(denominator) || double.IsInfinity(numerator) || denominator == 0d)
			return double.NaN;

		if (numerator == 0d || double.IsInfinity(denominator))
			return numerator;

		var negative = numerator < 0d;
		var remaining = negative ? numerator * -1d : numerator;
		var divisor = denominator < 0d ? denominator * -1d : denominator;

		while (remaining >= divisor)
		{
			var scaled = divisor;

			while (scaled <= remaining * 0.5d)
				scaled *= 2d;

			remaining -= scaled;
		}

		return negative ? remaining * -1d : remaining;
	}
}
