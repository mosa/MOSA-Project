// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal sealed class NovaBitmap
{
	private const int Width = 1280;
	private const int Height = 720;
	private const int RowSize = Width * 3;
	private readonly byte[] data;
	private readonly int offset;

	private NovaBitmap(byte[] data, int offset)
	{
		this.data = data;
		this.offset = offset;
	}

	public static bool TryCreate(byte[] data, out NovaBitmap bitmap, out bool truncated)
	{
		bitmap = null;
		truncated = false;
		if (data == null || data.Length < 54 || data[0] != 'B' || data[1] != 'M'
			|| Read32(data, 14) < 40 || Read32(data, 18) != Width || Read32(data, 22) != Height
			|| data[26] != 1 || data[27] != 0 || data[28] != 24 || data[29] != 0 || Read32(data, 30) != 0)
			return false;

		var offset = Read32(data, 10);
		if (offset < 54 || offset > data.Length || data.Length - offset < RowSize * Height)
		{
			truncated = true;
			return false;
		}
		bitmap = new NovaBitmap(data, offset);
		return true;
	}

	public uint GetPixel(int x, int y)
	{
		if (x < 0 || x >= Width || y < 0 || y >= Height)
			throw new ArgumentOutOfRangeException();
		var pixel = offset + (Height - 1 - y) * RowSize + x * 3;
		return 0xFF000000u | (uint)data[pixel + 2] << 16 | (uint)data[pixel + 1] << 8 | data[pixel];
	}

	public void DrawTo(Surface surface)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		var sourceWidth = Width;
		var sourceHeight = Height;
		if ((long)surface.Width * Height < (long)surface.Height * Width)
			sourceWidth = Math.Max(1, (int)((long)Height * surface.Width / surface.Height));
		else
			sourceHeight = Math.Max(1, (int)((long)Width * surface.Height / surface.Width));
		var left = (Width - sourceWidth) / 2;
		var top = (Height - sourceHeight) / 2;
		var sourceColumns = new int[surface.Width];
		for (var x = 0; x < surface.Width; x++)
			sourceColumns[x] = left + (int)((long)x * sourceWidth / surface.Width);
		Scheduler.ParallelFor(0, surface.Height, y =>
		{
			var sourceY = top + (int)((long)y * sourceHeight / surface.Height);
			for (var x = 0; x < surface.Width; x++)
				surface.SetPixel(x, y, GetPixel(sourceColumns[x], sourceY));
		});
	}

	private static int Read32(byte[] data, int offset) =>
		data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16 | data[offset + 3] << 24;
}
