// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>A stop in a linear gradient. Colors are premultiplied ARGB.</summary>
public readonly struct GradientStop
{
	/// <summary>The position in the inclusive range 0 to 65536.</summary>
	public int Position { get; }
	public uint Color { get; }

	public GradientStop(int position, uint color)
	{
		if (position < 0 || position > 65536)
			throw new ArgumentOutOfRangeException(nameof(position));
		var alpha = color >> 24;
		if (((color >> 16) & 255) > alpha || ((color >> 8) & 255) > alpha || (color & 255) > alpha)
			throw new ArgumentException("Gradient colors must be premultiplied ARGB.", nameof(color));
		Position = position;
		Color = color;
	}
}

/// <summary>A reusable, multi-stop linear gradient in surface coordinates.</summary>
public sealed class LinearGradient
{
	private const int Unit = 65536;
	private static readonly int[] DitherMatrix = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
	private readonly GradientStop[] stops;

	public LinearGradient(GradientStop[] stops)
	{
		if (stops == null)
			throw new ArgumentNullException(nameof(stops));
		if (stops.Length < 2)
			throw new ArgumentException("At least two stops are required.", nameof(stops));
		this.stops = new GradientStop[stops.Length];
		for (var i = 0; i < stops.Length; i++)
		{
			if (i != 0 && stops[i].Position <= stops[i - 1].Position)
				throw new ArgumentException("Gradient stop positions must increase strictly.", nameof(stops));
			this.stops[i] = stops[i];
		}
	}

	/// <summary>Samples a position in 16.16 units, clamping outside the stops.</summary>
	public uint Sample(int position) => SampleCore(position, -1);

	/// <summary>Samples with deterministic 4-by-4 ordered dithering in surface coordinates.</summary>
	public uint SampleDithered(int position, int x, int y) => SampleCore(position, DitherMatrix[(y & 3) * 4 + (x & 3)]);

	private uint SampleCore(int position, int threshold)
	{
		if (position <= stops[0].Position)
			return stops[0].Color;
		for (var i = 1; i < stops.Length; i++)
		{
			if (position <= stops[i].Position)
			{
				var previous = stops[i - 1];
				var next = stops[i];
				var distance = position - previous.Position;
				var length = next.Position - previous.Position;
				var bias = threshold < 0 ? length / 2 : (2 * threshold + 1) * length / 32;
				return Interpolate(previous.Color, next.Color, distance, length, bias);
			}
		}
		return stops[stops.Length - 1].Color;
	}

	/// <summary>Composites the gradient over a clipped rectangle of a surface.</summary>
	/// <remarks>The gradient endpoints specify the positions of the first and last 16.16 units.</remarks>
	public void Fill(Surface surface, int x, int y, int width, int height, int startX, int startY, int endX, int endY, bool dither = false)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		var dx = (double)endX - startX;
		var dy = (double)endY - startY;
		var lengthSquared = dx * dx + dy * dy;
		if (lengthSquared == 0)
			throw new ArgumentException("Gradient endpoints must differ.");
		if (width <= 0 || height <= 0)
			return;
		var left = Math.Max(0L, x);
		var top = Math.Max(0L, y);
		var right = Math.Min((long)surface.Width, (long)x + width);
		var bottom = Math.Min((long)surface.Height, (long)y + height);
		if (left >= right || top >= bottom)
			return;
		var stepX = dx * Unit / lengthSquared;
		var stepY = dy * Unit / lengthSquared;
		var rowPosition = ((double)left - startX) * stepX + ((double)top - startY) * stepY;
		if (dx == 0)
		{
			FillVertical(surface, (int)left, (int)right, (int)top, (int)bottom, rowPosition, stepY, dither);
			return;
		}
		if (dy == 0)
		{
			FillHorizontal(surface, (int)left, (int)right, (int)top, (int)bottom, rowPosition, stepX, dither);
			return;
		}
		for (var row = (int)top; row < bottom; row++)
		{
			var position = rowPosition;
			for (var column = (int)left; column < right; column++)
			{
				var fixedPosition = position <= 0 ? 0 : position >= Unit ? Unit : (int)(position + 0.5);
				var color = dither ? SampleDithered(fixedPosition, column, row) : Sample(fixedPosition);
				surface.BlendFill(column, row, 1, 1, color);
				position += stepX;
			}
			rowPosition += stepY;
		}
	}

	private void FillHorizontal(Surface surface, int left, int right, int top, int bottom, double rowPosition, double stepX, bool dither)
	{
		var columns = right - left;
		var cachedRows = dither ? Math.Min(4, bottom - top) : 1;
		var colors = new uint[columns * cachedRows];
		for (var row = 0; row < cachedRows; row++)
		{
			var position = rowPosition;
			for (var column = 0; column < columns; column++)
			{
				var fixedPosition = position <= 0 ? 0 : position >= Unit ? Unit : (int)(position + 0.5);
				colors[row * columns + column] = dither ? SampleDithered(fixedPosition, left + column, top + row) : Sample(fixedPosition);
				position += stepX;
			}
		}
		for (var row = top; row < bottom; row++)
		{
			var offset = (row - top) % cachedRows * columns;
			for (var column = 0; column < columns; column++)
			{
				var color = colors[offset + column];
				if ((color >> 24) == 255)
					surface.SetPixel(left + column, row, color);
				else
					surface.BlendFill(left + column, row, 1, 1, color);
			}
		}
	}

	private void FillVertical(Surface surface, int left, int right, int top, int bottom, double rowPosition, double stepY, bool dither)
	{
		var colors = dither ? new uint[4] : null;
		for (var row = top; row < bottom; row++)
		{
			var position = rowPosition <= 0 ? 0 : rowPosition >= Unit ? Unit : (int)(rowPosition + 0.5);
			if (!dither)
			{
				surface.BlendFill(left, row, right - left, 1, Sample(position));
			}
			else
			{
				for (var i = 0; i < colors.Length; i++)
					colors[i] = SampleDithered(position, i, row);
				for (var column = left; column < right; column++)
					surface.BlendFill(column, row, 1, 1, colors[column & 3]);
			}
			rowPosition += stepY;
		}
	}

	private static uint Interpolate(uint first, uint second, int position, int length, int bias)
	{
		return Channel(first >> 24, second >> 24, position, length, bias) << 24
			| Channel((first >> 16) & 255, (second >> 16) & 255, position, length, bias) << 16
			| Channel((first >> 8) & 255, (second >> 8) & 255, position, length, bias) << 8
			| Channel(first & 255, second & 255, position, length, bias);
	}

	private static uint Channel(uint first, uint second, int position, int length, int bias) =>
		(uint)(((long)first * (length - position) + (long)second * position + bias) / length);
}
