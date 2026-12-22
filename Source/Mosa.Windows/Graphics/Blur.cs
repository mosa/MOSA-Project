// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>Separable blurs for premultiplied-ARGB surface regions.</summary>
public static class Blur
{
	/// <summary>Blurs an in-bounds region with a truncated Gaussian of standard deviation radius / 3.</summary>
	/// <remarks>Extends edge pixels at the region boundaries. Temporary storage is limited to the region
	/// and kernel. The fixed-point kernel approximates the Gaussian exponential without runtime math libraries.</remarks>
	public static void Gaussian(Surface surface, int x, int y, int width, int height, int radius)
	{
		if (surface == null) throw new ArgumentNullException(nameof(surface));
		if (x < 0 || y < 0 || width <= 0 || height <= 0 || (long)x + width > surface.Width
			|| (long)y + height > surface.Height || (long)width * height > int.MaxValue)
			throw new ArgumentOutOfRangeException();
		if (radius < 0 || radius > 128) throw new ArgumentOutOfRangeException(nameof(radius));
		if (radius == 0) return;

		var weights = new int[radius + 1];
		weights[0] = 16384;
		var total = weights[0];
		for (var i = 1; i <= radius; i++)
		{
			var value = 1.0 + 4.5 * i * i / ((double)radius * radius * 4096);
			for (var step = 0; step < 12; step++) value *= value;
			weights[i] = (int)(16384 / value + 0.5);
			total += 2 * weights[i];
		}
		var temporary = new uint[width * height];
		for (var row = 0; row < height; row++)
			for (var column = 0; column < width; column++)
			{
				int a = 0, r = 0, g = 0, b = 0;
				for (var i = -radius; i <= radius; i++)
					Add(surface.GetPixel(x + Clamp((long)column + i, width), y + row), weights[Math.Abs(i)], ref a, ref r, ref g, ref b);
				temporary[row * width + column] = Pack(a, r, g, b, total);
			}
		for (var row = 0; row < height; row++)
			for (var column = 0; column < width; column++)
			{
				int a = 0, r = 0, g = 0, b = 0;
				for (var i = -radius; i <= radius; i++)
					Add(temporary[Clamp((long)row + i, height) * width + column], weights[Math.Abs(i)], ref a, ref r, ref g, ref b);
				surface.SetPixel(x + column, y + row, Pack(a, r, g, b, total));
			}
	}

	/// <summary>Blurs an in-bounds region in place, extending its edge pixels at the region boundaries.</summary>
	/// <remarks>Each pass approximates a Gaussian kernel; three passes provide a smoother result than one.
	/// Temporary storage is limited to the specified region. Pixels outside it are never read or written.</remarks>
	public static void Box(Surface surface, int x, int y, int width, int height, int radius, int passes = 1)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		if (x < 0 || y < 0 || width <= 0 || height <= 0 || (long)x + width > surface.Width
			|| (long)y + height > surface.Height || (long)width * height > int.MaxValue)
			throw new ArgumentOutOfRangeException();
		if (radius < 0 || radius > 1024)
			throw new ArgumentOutOfRangeException(nameof(radius));
		if (passes < 1 || passes > 16)
			throw new ArgumentOutOfRangeException(nameof(passes));
		if (radius == 0)
			return;
		var temporary = new uint[width * height];
		var count = radius * 2 + 1;
		for (var pass = 0; pass < passes; pass++)
		{
			for (var row = 0; row < height; row++)
			{
				int a = 0, r = 0, g = 0, b = 0;
				for (var i = -radius; i <= radius; i++)
					Add(surface.GetPixel(x + Clamp(i, width), y + row), 1, ref a, ref r, ref g, ref b);
				for (var column = 0; column < width; column++)
				{
					temporary[row * width + column] = Pack(a, r, g, b, count);
					Add(surface.GetPixel(x + Clamp((long)column - radius, width), y + row), -1, ref a, ref r, ref g, ref b);
					Add(surface.GetPixel(x + Clamp((long)column + radius + 1, width), y + row), 1, ref a, ref r, ref g, ref b);
				}
			}
			for (var column = 0; column < width; column++)
			{
				int a = 0, r = 0, g = 0, b = 0;
				for (var i = -radius; i <= radius; i++)
					Add(temporary[Clamp(i, height) * width + column], 1, ref a, ref r, ref g, ref b);
				for (var row = 0; row < height; row++)
				{
					surface.SetPixel(x + column, y + row, Pack(a, r, g, b, count));
					Add(temporary[Clamp((long)row - radius, height) * width + column], -1, ref a, ref r, ref g, ref b);
					Add(temporary[Clamp((long)row + radius + 1, height) * width + column], 1, ref a, ref r, ref g, ref b);
				}
			}
		}
	}

	private static int Clamp(long value, int length) => value < 0 ? 0 : value >= length ? length - 1 : (int)value;

	private static void Add(uint color, int sign, ref int a, ref int r, ref int g, ref int b)
	{
		a += (int)(color >> 24) * sign;
		r += (int)((color >> 16) & 255) * sign;
		g += (int)((color >> 8) & 255) * sign;
		b += (int)(color & 255) * sign;
	}

	private static uint Pack(int a, int r, int g, int b, int count) =>
		(uint)((a + count / 2) / count) << 24 | (uint)((r + count / 2) / count) << 16
		| (uint)((g + count / 2) / count) << 8 | (uint)((b + count / 2) / count);
}
