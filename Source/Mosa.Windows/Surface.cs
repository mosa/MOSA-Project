// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>
/// A software image with premultiplied ARGB pixels and a stride measured in pixels.
/// </summary>
public sealed class Surface
{
	private readonly uint[] pixels;

	public int Width { get; }
	public int Height { get; }
	public int Stride { get; }
	/// <summary>True only when every visible pixel is known to be opaque.</summary>
	public bool IsOpaque { get; private set; }

	public Surface(int width, int height, int stride)
	{
		if (width <= 0 || height <= 0 || stride < width || (long)stride * height > int.MaxValue)
			throw new ArgumentOutOfRangeException();

		Width = width;
		Height = height;
		Stride = stride;
		pixels = new uint[stride * height];
	}

	public uint GetPixel(int x, int y)
	{
		ValidateCoordinates(x, y);
		return pixels[y * Stride + x];
	}

	public void SetPixel(int x, int y, uint color)
	{
		ValidateCoordinates(x, y);
		pixels[y * Stride + x] = color;
		if ((color >> 24) != 255)
			IsOpaque = false;
	}

	public void Fill(int x, int y, int width, int height, uint color)
	{
		if (width <= 0 || height <= 0)
			return;

		var left = Math.Max(0L, x);
		var top = Math.Max(0L, y);
		var right = Math.Min((long)Width, (long)x + width);
		var bottom = Math.Min((long)Height, (long)y + height);
		if (right > left && bottom > top)
		{
			if (left == 0 && top == 0 && right == Width && bottom == Height)
				IsOpaque = (color >> 24) == 255;
			else if ((color >> 24) != 255)
				IsOpaque = false;
		}
		var firstColumn = (int)left;
		var columnCount = (int)(right - left);
		for (var row = (int)top; row < bottom; row++)
		{
			var index = row * Stride + firstColumn;
			var end = index + columnCount;
			while (index < end)
				pixels[index++] = color;
		}
	}

	/// <summary>Composites a clipped premultiplied color over the surface.</summary>
	public void BlendFill(int x, int y, int width, int height, uint color)
	{
		var alpha = color >> 24;
		if (alpha == 0 || width <= 0 || height <= 0)
			return;
		if (alpha == 255)
		{
			Fill(x, y, width, height, color);
			return;
		}
		var left = Math.Max(0L, x);
		var top = Math.Max(0L, y);
		var right = Math.Min((long)Width, (long)x + width);
		var bottom = Math.Min((long)Height, (long)y + height);
		var firstColumn = (int)left;
		var columnCount = (int)(right - left);
		for (var row = (int)top; row < bottom; row++)
		{
			var index = row * Stride + firstColumn;
			var end = index + columnCount;
			while (index < end)
			{
				pixels[index] = Blend(color, pixels[index], 255 - alpha);
				index++;
			}
		}
	}

	/// <summary>Composites a clipped source rectangle using premultiplied source-over alpha.</summary>
	public void Blit(Surface source, int sourceX, int sourceY, int destinationX, int destinationY, int width, int height)
	{
		if (source == null)
			throw new ArgumentNullException(nameof(source));
		if (source == this)
			throw new ArgumentException("Use Copy for overlapping regions.", nameof(source));
		if (width <= 0 || height <= 0)
			return;

		var left = Math.Max(0L, Math.Max(-(long)sourceX, -(long)destinationX));
		var top = Math.Max(0L, Math.Max(-(long)sourceY, -(long)destinationY));
		var right = Math.Min((long)width, Math.Min((long)source.Width - sourceX, (long)Width - destinationX));
		var bottom = Math.Min((long)height, Math.Min((long)source.Height - sourceY, (long)Height - destinationY));
		var columnCount = (int)(right - left);
		for (var row = top; row < bottom; row++)
		{
			var sourceIndex = (int)(sourceY + row) * source.Stride + (int)(sourceX + left);
			var destinationIndex = (int)(destinationY + row) * Stride + (int)(destinationX + left);
			var end = sourceIndex + columnCount;
			if (source.IsOpaque)
			{
				while (sourceIndex < end)
					pixels[destinationIndex++] = source.pixels[sourceIndex++];
				continue;
			}
			while (sourceIndex < end)
			{
				var foreground = source.pixels[sourceIndex++];
				var alpha = foreground >> 24;
				if (alpha == 255)
					pixels[destinationIndex] = foreground;
				else if (alpha != 0)
					pixels[destinationIndex] = Blend(foreground, pixels[destinationIndex], 255 - alpha);
				destinationIndex++;
			}
		}
	}

	internal void BlendPixelCoverage(int x, int y, uint color, int coverage)
	{
		if (coverage <= 0)
			return;
		if (coverage >= 255)
		{
			BlendFill(x, y, 1, 1, color);
			return;
		}
		var alpha = (color >> 24) * (uint)coverage;
		var red = ((color >> 16) & 255) * (uint)coverage;
		var green = ((color >> 8) & 255) * (uint)coverage;
		var blue = (color & 255) * (uint)coverage;
		var source = ((alpha + 127) / 255 << 24) | ((red + 127) / 255 << 16)
			| ((green + 127) / 255 << 8) | ((blue + 127) / 255);
		var index = y * Stride + x;
		var sourceAlpha = source >> 24;
		if (sourceAlpha == 255)
			pixels[index] = source;
		else if (sourceAlpha != 0)
			pixels[index] = Blend(source, pixels[index], 255 - sourceAlpha);
	}

	private static uint Blend(uint foreground, uint background, uint inverseAlpha)
	{
		var a = (foreground >> 24) + ((background >> 24) * inverseAlpha + 127) / 255;
		var r = ((foreground >> 16) & 255) + (((background >> 16) & 255) * inverseAlpha + 127) / 255;
		var g = ((foreground >> 8) & 255) + (((background >> 8) & 255) * inverseAlpha + 127) / 255;
		var b = (foreground & 255) + ((background & 255) * inverseAlpha + 127) / 255;
		return (a << 24) | (r << 16) | (g << 8) | b;
	}

	/// <summary>Copies an entirely in-bounds rectangle, including overlapping copies.</summary>
	public void Copy(int sourceX, int sourceY, int destinationX, int destinationY, int width, int height)
	{
		ValidateRectangle(sourceX, sourceY, width, height);
		ValidateRectangle(destinationX, destinationY, width, height);

		var start = 0;
		var end = height;
		var step = 1;
		if (destinationY > sourceY)
		{
			start = height - 1;
			end = -1;
			step = -1;
		}

		for (var row = start; row != end; row += step)
		{
			var source = (sourceY + row) * Stride + sourceX;
			var destination = (destinationY + row) * Stride + destinationX;
			if (destination > source && destination < source + width)
			{
				for (var column = width - 1; column >= 0; column--)
					pixels[destination + column] = pixels[source + column];
			}
			else
			{
				for (var column = 0; column < width; column++)
					pixels[destination + column] = pixels[source + column];
			}
		}
	}

	private void ValidateCoordinates(int x, int y)
	{
		if (x < 0 || y < 0 || x >= Width || y >= Height)
			throw new ArgumentOutOfRangeException();
	}

	private void ValidateRectangle(int x, int y, int width, int height)
	{
		if (x < 0 || y < 0 || width < 0 || height < 0 || (long)x + width > Width || (long)y + height > Height)
			throw new ArgumentOutOfRangeException();
	}
}
