// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>Operations on premultiplied ARGB colors with eight bits per channel.</summary>
public static class Color32
{
	/// <summary>Converts straight-alpha channels into premultiplied ARGB.</summary>
	public static uint FromArgb(byte alpha, byte red, byte green, byte blue) =>
		(uint)alpha << 24 | Multiply(red, alpha) << 16 | Multiply(green, alpha) << 8 | Multiply(blue, alpha);

	/// <summary>Applies an additional opacity to every premultiplied channel.</summary>
	public static uint Opacity(uint color, byte opacity) =>
		Multiply(color >> 24, opacity) << 24 | Multiply((color >> 16) & 255, opacity) << 16
		| Multiply((color >> 8) & 255, opacity) << 8 | Multiply(color & 255, opacity);

	/// <summary>Composites a premultiplied source over a premultiplied destination.</summary>
	public static uint SourceOver(uint source, uint destination) => OverWithInverse(source, destination, 255 - (source >> 24));

	/// <summary>Interpolates premultiplied channels with a position from zero to 65536.</summary>
	public static uint Interpolate(uint first, uint second, int position)
	{
		if (position < 0 || position > 65536) throw new ArgumentOutOfRangeException(nameof(position));
		return InterpolateChannel(first >> 24, second >> 24, position) << 24
			| InterpolateChannel((first >> 16) & 255, (second >> 16) & 255, position) << 16
			| InterpolateChannel((first >> 8) & 255, (second >> 8) & 255, position) << 8
			| InterpolateChannel(first & 255, second & 255, position);
	}

	/// <summary>Clamped component-wise addition of premultiplied colors.</summary>
	public static uint Add(uint first, uint second) =>
		Clamp((first >> 24) + (second >> 24)) << 24
		| Clamp(((first >> 16) & 255) + ((second >> 16) & 255)) << 16
		| Clamp(((first >> 8) & 255) + ((second >> 8) & 255)) << 8
		| Clamp((first & 255) + (second & 255));

	/// <summary>Component-wise multiplication of premultiplied colors.</summary>
	public static uint Modulate(uint first, uint second) =>
		Multiply(first >> 24, second >> 24) << 24
		| Multiply((first >> 16) & 255, (second >> 16) & 255) << 16
		| Multiply((first >> 8) & 255, (second >> 8) & 255) << 8
		| Multiply(first & 255, second & 255);

	internal static uint OverWithInverse(uint source, uint destination, uint inverseAlpha)
	{
		var a = (source >> 24) + Multiply(destination >> 24, inverseAlpha);
		var r = ((source >> 16) & 255) + Multiply((destination >> 16) & 255, inverseAlpha);
		var g = ((source >> 8) & 255) + Multiply((destination >> 8) & 255, inverseAlpha);
		var b = (source & 255) + Multiply(destination & 255, inverseAlpha);
		return a << 24 | r << 16 | g << 8 | b;
	}

	private static uint Multiply(uint value, uint factor) => (value * factor + 127) / 255;
	private static uint Clamp(uint value) => value > 255 ? 255 : value;
	private static uint InterpolateChannel(uint first, uint second, int position) =>
		(uint)(((long)first * (65536 - position) + (long)second * position + 32768) / 65536);
}
