// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>A bounded, half-open rectangle in pixel coordinates.</summary>
public readonly struct Rectangle
{
	public int X { get; }
	public int Y { get; }
	public int Width { get; }
	public int Height { get; }
	public bool IsEmpty => Width == 0 || Height == 0;

	public Rectangle(int x, int y, int width, int height)
	{
		if (width < 0 || height < 0)
			throw new ArgumentOutOfRangeException();
		X = x;
		Y = y;
		Width = width;
		Height = height;
	}

	public Rectangle Intersect(Rectangle other)
	{
		var left = Math.Max((long)X, other.X);
		var top = Math.Max((long)Y, other.Y);
		var right = Math.Min((long)X + Width, (long)other.X + other.Width);
		var bottom = Math.Min((long)Y + Height, (long)other.Y + other.Height);
		if (right <= left || bottom <= top)
			return new Rectangle(0, 0, 0, 0);
		return new Rectangle((int)left, (int)top, (int)(right - left), (int)(bottom - top));
	}
}
