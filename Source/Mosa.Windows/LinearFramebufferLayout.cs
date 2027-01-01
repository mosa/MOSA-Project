// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Validated byte geometry for a 32-bit linear framebuffer.</summary>
public readonly struct LinearFramebufferLayout
{
	public int Width { get; }
	public int Height { get; }
	public uint Pitch { get; }
	public uint ByteLength { get; }
	public RgbPixelFormat Format { get; }

	public LinearFramebufferLayout(int width, int height, uint pitch, RgbPixelFormat format)
	{
		if (width <= 0 || height <= 0 || (ulong)width * 4 > pitch || (ulong)pitch * (uint)height > uint.MaxValue)
			throw new ArgumentOutOfRangeException();
		if (!format.IsValid)
			throw new ArgumentException("The pixel format is invalid.", nameof(format));
		Width = width;
		Height = height;
		Pitch = pitch;
		ByteLength = pitch * (uint)height;
		Format = format;
	}

	public uint GetOffset(int x, int y)
	{
		if (x < 0 || x >= Width || y < 0 || y >= Height)
			throw new ArgumentOutOfRangeException();
		return (uint)y * Pitch + (uint)x * 4;
	}
}
