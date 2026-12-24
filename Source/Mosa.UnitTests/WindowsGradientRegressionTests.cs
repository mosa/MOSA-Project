// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using Mosa.Windows;
using Mosa.Windows.Graphics;

namespace Mosa.UnitTests;

public static class WindowsGradientRegressionTests
{
	[MosaUnitTest(16744448L, 65536)]
	[MosaUnitTest(4210688L, 65536)]
	[MosaUnitTest(-4210688L, 65536)]
	public static long DivideByInt(long value, int divisor) => value / divisor;

	[MosaUnitTest(16744448L, 65536L)]
	[MosaUnitTest(4210688L, 65536L)]
	[MosaUnitTest(120L, 2L)]
	[MosaUnitTest(120L, 3L)]
	[MosaUnitTest(120L, 7L)]
	public static long DivideByLong(long value, long divisor) => value / divisor;

	[MosaUnitTest(0d)]
	[MosaUnitTest(0.25d)]
	[MosaUnitTest(1d)]
	[MosaUnitTest(2d)]
	[MosaUnitTest(4d)]
	[MosaUnitTest(144d)]
	public static double SquareRoot(double value) => Math.Sqrt(value);

	[MosaUnitTest(16384)]
	[MosaUnitTest(32768)]
	[MosaUnitTest(65536)]
	public static uint AlphaChannel(int position) => Channel(255, 255, position, 65536, 32768);

	[MosaUnitTest(16384)]
	[MosaUnitTest(32768)]
	[MosaUnitTest(65536)]
	public static uint ColorChannel(int position) => Channel(0, 255, position, 65536, 32768);

	[MosaUnitTest(16384)]
	[MosaUnitTest(32768)]
	[MosaUnitTest(65536)]
	public static uint InterpolateChannels(int position)
	{
		return Channel(255, 255, position, 65536, 32768) << 24
			| Channel(0, 255, position, 65536, 32768) << 16
			| Channel(0, 255, position, 65536, 32768) << 8
			| Channel(0, 255, position, 65536, 32768);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint Channel(uint first, uint second, int position, int length, int bias) =>
		(uint)(((long)first * (length - position) + (long)second * position + bias) / length);

	[MosaUnitTest(0)]
	[MosaUnitTest(16384)]
	[MosaUnitTest(32768)]
	[MosaUnitTest(65536)]
	public static uint Sample(int position)
	{
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0xFF000000),
			new GradientStop(65536, 0xFFFFFFFF)
		});

		return gradient.Sample(position);
	}

	[MosaUnitTest(0, 0)]
	[MosaUnitTest(1, 0)]
	[MosaUnitTest(2, 0)]
	[MosaUnitTest(1, 1)]
	[MosaUnitTest(3, 0)]
	[MosaUnitTest(0, 2)]
	public static uint ClippedPixel(int x, int y)
	{
		var surface = new Surface(4, 3, 7);
		surface.Fill(0, 0, 4, 3, 0xFF123456);
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0xFF000000),
			new GradientStop(65536, 0xFFFFFFFF)
		});

		gradient.Fill(surface, -1, 0, 4, 2, 0, 0, 2, 2);

		return surface.GetPixel(x, y);
	}

	[MosaUnitTest(2)]
	[MosaUnitTest(3)]
	[MosaUnitTest(4)]
	public static uint RadialPixel(int x)
	{
		var gradient = new RadialGradient(new[]
		{
			new GradientStop(0, 0xFF000000),
			new GradientStop(65536, 0xFFFFFFFF)
		});
		var surface = new Surface(5, 5, 7);

		gradient.Fill(surface, 0, 0, 5, 5, 2, 2, 2, 2);

		return surface.GetPixel(x, 2);
	}

	[MosaUnitTest]
	public static int DitherCount()
	{
		var gradient = new LinearGradient(new[] { new GradientStop(0, 0), new GradientStop(65536, 0x01010101) });
		var count = 0;

		for (var y = 0; y < 4; y++)
			for (var x = 0; x < 4; x++)
				if (gradient.SampleDithered(32768, x, y) != 0)
					count++;

		return count;
	}
}
