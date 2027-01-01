// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>One-time background generation using premultiplied ARGB colors.</summary>
public static class Backgrounds
{
	public static void FillLinear(Surface surface, uint start, uint end, bool vertical)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		var length = vertical ? surface.Height : surface.Width;
		for (var position = 0; position < length; position++)
		{
			var color = length == 1 ? start : Interpolate(start, end, position, length - 1);
			if (vertical)
				surface.Fill(0, position, surface.Width, 1, color);
			else
				surface.Fill(position, 0, 1, surface.Height, color);
		}
	}

	public static void FillRadial(Surface surface, int centerX, int centerY, int radius, uint center, uint edge)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		if (radius <= 0)
			throw new ArgumentOutOfRangeException(nameof(radius));
		var radiusSquared = (long)radius * radius;
		for (var y = 0; y < surface.Height; y++)
			for (var x = 0; x < surface.Width; x++)
			{
				var dx = (long)x - centerX;
				var dy = (long)y - centerY;
				if (dx <= -radius || dx >= radius || dy <= -radius || dy >= radius)
				{
					surface.SetPixel(x, y, edge);
					continue;
				}
				var squared = dx * dx + dy * dy;
				var distance = squared >= radiusSquared ? radius : SquareRoot(squared, radius);
				surface.SetPixel(x, y, Interpolate(center, edge, distance, radius));
			}
	}

	private static int SquareRoot(long value, int maximum)
	{
		long low = 0;
		long high = maximum;
		while (low < high)
		{
			var middle = (low + high + 1) / 2;
			if (middle * middle <= value)
				low = middle;
			else
				high = middle - 1;
		}
		return (int)low;
	}

	private static uint Interpolate(uint start, uint end, int position, int length)
	{
		var a = Channel(start >> 24, end >> 24, position, length);
		var r = Channel((start >> 16) & 255, (end >> 16) & 255, position, length);
		var g = Channel((start >> 8) & 255, (end >> 8) & 255, position, length);
		var b = Channel(start & 255, end & 255, position, length);
		return a << 24 | r << 16 | g << 8 | b;
	}

	private static uint Channel(uint start, uint end, int position, int length) =>
		(uint)(((long)start * (length - position) + (long)end * position) / length);
}
