// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using Mosa.Runtime.x86;

namespace Mosa.Runtime.Math.x86;

internal static class Division
{
	/* Single and Double Remainder */

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static double RemR8(double n, double d)
	{
		if (double.IsInfinity(d))
		{
			if (double.IsInfinity(n))
				return double.NaN;
			else
				return n;
		}
		else if (double.IsInfinity(n))
		{
			return double.NaN;
		}

		if (double.IsNaN(n) || double.IsNaN(d))
			return double.NaN;

		if (d == 0d)
			return double.NaN;

		if (n == 0d)
			return n;

		return Remainder(n, d);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static float RemR4(float n, float d)
	{
		if (float.IsInfinity(d))
		{
			if (float.IsInfinity(n))
				return float.NaN;
			else
				return n;
		}
		else if (float.IsInfinity(n))
		{
			return float.NaN;
		}

		if (float.IsNaN(n) || float.IsNaN(d))
			return float.NaN;

		if (d == 0f)
			return float.NaN;

		if (n == 0f)
			return n;

		return Remainder(n, d);
	}

	private static double Remainder(double n, double d)
	{
		var negative = n < 0d;
		n = System.Math.Abs(n);
		d = System.Math.Abs(d);

		if (n < d)
			return negative ? -n : n;

		for (var i = 0; i < 2200 && n >= d; i++)
		{
			var difference = GetExponent(n) - GetExponent(d);
			if (difference < 0)
				difference = 0;

			var scaled = d;
			for (var j = 0; j < difference; j++)
			{
				var doubled = scaled * 2d;
				if (doubled > n)
				{
					scaled *= 0.5d;
					break;
				}
				scaled = doubled;
			}

			if (scaled > n)
				scaled *= 0.5d;
			n -= scaled;
			if (n < 0d)
				n = 0d;
		}

		return negative ? -n : n;
	}

	private static float Remainder(float n, float d)
	{
		var negative = n < 0f;
		n = System.Math.Abs(n);
		d = System.Math.Abs(d);

		if (n < d)
			return negative ? -n : n;

		for (var i = 0; i < 2200 && n >= d; i++)
		{
			var difference = GetExponent(n) - GetExponent(d);
			if (difference < 0)
				difference = 0;

			var scaled = d;
			for (var j = 0; j < difference; j++)
			{
				var doubled = scaled * 2f;
				if (doubled > n)
				{
					scaled *= 0.5f;
					break;
				}
				scaled = doubled;
			}

			if (scaled > n)
				scaled *= 0.5f;
			n -= scaled;
			if (n < 0f)
				n = 0f;
		}

		return negative ? -n : n;
	}

	private static int GetExponent(double value)
	{
		var bits = (ulong)BitConverter.DoubleToInt64Bits(value);
		var exponent = (int)((bits >> 52) & 0x7FF);
		if (exponent != 0)
			return exponent - 1023;

		var mantissa = bits & ((1UL << 52) - 1);
		for (var i = 51; i >= 0; i--)
			if ((mantissa & (1UL << i)) != 0)
				return -1074 + i;
		return -1074;
	}

	private static int GetExponent(float value)
	{
		var bits = (uint)BitConverter.SingleToInt32Bits(value);
		var exponent = (int)((bits >> 23) & 0xFF);
		if (exponent != 0)
			return exponent - 127;

		var mantissa = bits & 0x7FFFFF;
		for (var i = 22; i >= 0; i--)
			if ((mantissa & (1u << i)) != 0)
				return -149 + i;
		return -149;
	}
}
