// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>A solid premultiplied-ARGB fill paint.</summary>
public readonly struct Paint
{
	public uint Color { get; }

	public Paint(uint premultipliedArgb)
	{
		var alpha = (premultipliedArgb >> 24) & 255;
		if (((premultipliedArgb >> 16) & 255) > alpha || ((premultipliedArgb >> 8) & 255) > alpha || (premultipliedArgb & 255) > alpha)
			throw new ArgumentException("Paint colors must be premultiplied ARGB.", nameof(premultipliedArgb));
		Color = premultipliedArgb;
	}
}

public enum FillRule
{
	NonZero,
	EvenOdd
}
