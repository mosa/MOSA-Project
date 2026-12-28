// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Drawing;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.Graphics;

/// <summary>
/// A 32 bpp versatile frame buffer that works with physical and virtual outputs. Given two X and Y coordinates, the lambda method
/// GetOffset provides the correct offset within the buffer. This frame buffer implements software-accelerated drawing methods.
/// For hardware-accelerated ones, check the graphics device driver you're using.
/// </summary>
public sealed class FrameBuffer32
{
	private const uint BytesPerPixel = 4;

	private ConstrainedPointer Buffer { get; }

	public uint Width { get; }

	public uint Height { get; }

	private readonly Func<uint, uint, uint> GetOffset;
	private readonly Func<IDisposable> acquireLifetime;

	public FrameBuffer32(ConstrainedPointer buffer, uint width, uint height, Func<uint, uint, uint> getOffset)
		: this(buffer, width, height, getOffset, null)
	{ }

	/// <summary>
	/// Creates a framebuffer whose backing can be revoked. This additive overload
	/// preserves the original four-argument constructor for existing callers.
	/// The factory must be thread-safe and nonblocking, and must return an
	/// independent, idempotent lease that keeps the backing alive until disposed,
	/// or throw if revoked.
	/// </summary>
	public FrameBuffer32(ConstrainedPointer buffer, uint width, uint height, Func<uint, uint, uint> getOffset, Func<IDisposable> acquireLifetime)
	{
		Buffer = buffer;
		Width = width;
		Height = height;
		GetOffset = getOffset;
		this.acquireLifetime = acquireLifetime;
	}

	public FrameBuffer32 Clone() => new FrameBuffer32(HAL.AllocateMemory(Buffer.Size, 0), Width, Height, GetOffset);

	private IDisposable Acquire()
	{
		if (acquireLifetime == null)
			return null;
		return acquireLifetime() ?? throw new InvalidOperationException("The framebuffer lifetime factory returned no lease");
	}

	private IDisposable AcquirePair(FrameBuffer32 other, out IDisposable otherLease)
	{
		if (other == null)
			throw new ArgumentNullException(nameof(other));
		otherLease = null;
		var lease = Acquire();
		try
		{
			// Acquire both even when the factory is shared. Acquisition must be
			// nonblocking so this cannot introduce a lock-order deadlock.
			otherLease = other.Acquire();
			return lease;
		}
		catch
		{
			lease?.Dispose();
			throw;
		}
	}

	public void SetPixel(uint color, uint x, uint y)
	{
		if (x >= Width || y >= Height)
			return;

		var lease = Acquire();
		try
		{
			SetPixelCore(color, x, y);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	private void SetPixelCore(uint color, uint x, uint y)
	{
		if (x >= Width || y >= Height)
			return;
		Buffer.Write32(GetOffset(x, y), color);
	}

	public void SetPixels(uint[] pixels, uint x, uint y, int width, int height)
	{
		if (pixels == null)
			throw new ArgumentNullException(nameof(pixels));
		if (width < 0 || height < 0 || (long)width * height > pixels.Length || x > Width || y > Height
			|| (uint)width > Width - x || (uint)height > Height - y)
			throw new ArgumentOutOfRangeException(nameof(width));

		var lease = Acquire();
		try
		{
			var index = 0;
			for (var row = 0; row < height; row++)
				for (var column = 0; column < width; column++)
					SetPixelCore(pixels[index++], x + (uint)column, y + (uint)row);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	public uint GetPixel(uint x, uint y)
	{
		if (x >= Width || y >= Height)
			return 0;

		var lease = Acquire();
		try
		{
			return GetPixelCore(x, y);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	private uint GetPixelCore(uint x, uint y)
	{
		if (x >= Width || y >= Height)
			return 0;
		return Buffer.Read32(GetOffset(x, y));
	}

	public void DrawRectangle(uint color, uint x, uint y, uint wi, uint h, uint we)
	{
		var lease = Acquire();
		try
		{
			DrawRectangleCore(color, x, y, wi, h, we);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	private void DrawRectangleCore(uint color, uint x, uint y, uint wi, uint h, uint we)
	{
		FillRectangleCore(color, x, y, wi, we);
		FillRectangleCore(color, x, y, we, h);
		FillRectangleCore(color, x + (wi - we), y, we, h);
		FillRectangleCore(color, x, y + (h - we), wi, we);
	}

	public void DrawFilledRoundedRectangle(uint color, uint x, uint y, uint w, uint h, uint r)
	{
		var lease = Acquire();
		try
		{
			DrawFilledRoundedRectangleCore(color, x, y, w, h, r);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	private void DrawFilledRoundedRectangleCore(uint color, uint x, uint y, uint w, uint h, uint r)
	{
		FillRectangleCore(color, x + r, y, w - r * 2, h);
		FillRectangleCore(color, x, y + r, w, h - r * 2);
		FillCircleCore(color, x + r, y + r, r);
		FillCircleCore(color, x + w - r - 1, y + r, r);
		FillCircleCore(color, x + r, y + h - r - 1, r);
		FillCircleCore(color, x + w - r - 1, y + h - r - 1, r);
	}

	public void DrawBuffer(FrameBuffer32 buffer, uint x, uint y, uint transparentColor)
	{
		var lease = AcquirePair(buffer, out var bufferLease);
		try
		{
			DrawBufferCore(buffer, x, y, transparentColor);
		}
		finally
		{
			try
			{
				bufferLease?.Dispose();
			}
			finally
			{
				lease?.Dispose();
			}
		}
	}

	private void DrawBufferCore(FrameBuffer32 buffer, uint x, uint y, uint transparentColor)
	{
		var wi = Math.Clamp(buffer.Width, 0, Width - x);
		var he = Math.Clamp(buffer.Height, 0, Height - y);
		if (x >= Width || y >= Height)
			return;

		for (var h = 0u; h < he; h++)
			for (var w = 0u; w < wi; w++)
			{
				var color = buffer.GetPixelCore(w, h);
				if (color != transparentColor)
					SetPixelCore(color, x + w, y + h);
			}
	}

	public void DrawBuffer(FrameBuffer32 buffer, uint x, uint y, bool alpha)
	{
		var lease = AcquirePair(buffer, out var bufferLease);
		try
		{
			DrawBufferCore(buffer, x, y, alpha);
		}
		finally
		{
			try
			{
				bufferLease?.Dispose();
			}
			finally
			{
				lease?.Dispose();
			}
		}
	}

	private void DrawBufferCore(FrameBuffer32 buffer, uint x, uint y, bool alpha)
	{
		if (alpha)
		{
			var wi = Math.Clamp(buffer.Width, 0, Width - x);
			var he = Math.Clamp(buffer.Height, 0, Height - y);
			if (x >= Width || y >= Height)
				return;

			for (var h = 0u; h < he; h++)
				for (var w = 0u; w < wi; w++)
				{
					var xx = x + w;
					var yy = y + h;
					SetPixelCore(AlphaBlendCore(xx, yy, buffer.GetPixelCore(w, h)), xx, yy);
				}
		}
		else
		{
			if (x >= Width || y >= Height)
				return;

			var wb = buffer.Width * BytesPerPixel;
			var count = Math.Clamp(buffer.Width, 0, Width - x) * BytesPerPixel;
			var height = Math.Clamp(buffer.Height, 0, Height - y);

			for (var h = 0u; h < height; h++)
				Internal.MemoryCopy(
					Buffer.Address + (Width * (y + h) + x) * BytesPerPixel,
					buffer.Buffer.Address + wb * h,
					count);
		}
	}

	private uint AlphaBlendCore(uint x, uint y, uint color)
	{
		// TODO: Replace without using the Color class

		var foreground = Color.FromArgb((int)color);
		var background = Color.FromArgb((int)GetPixelCore(x, y));

		int alphac = foreground.A;
		var invAlpha = 255 - alphac;

		var newR = (byte)(((foreground.R * alphac + invAlpha * background.R) >> 8) & 0xFF);
		var newG = (byte)(((foreground.G * alphac + invAlpha * background.G) >> 8) & 0xFF);
		var newB = (byte)(((foreground.B * alphac + invAlpha * background.B) >> 8) & 0xFF);

		return (uint)Color.ToArgb(newR, newG, newB);
	}

	public void FillRectangle(uint color, uint x, uint y, uint w, uint h)
	{
		var lease = Acquire();
		try
		{
			FillRectangleCore(color, x, y, w, h);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	private void FillRectangleCore(uint color, uint x, uint y, uint w, uint h)
	{
		w = Math.Clamp(w, 0, Width - x);
		h = Math.Clamp(h, 0, Height - y);
		if (x >= Width || y >= Height)
			return;

		var wb = w * BytesPerPixel;
		for (var he = 0; he < h; he++)
			Internal.MemorySet(Buffer.Address + (Width * (y + he) + x) * BytesPerPixel, color, wb);
	}

	public void FillCircle(uint color, uint x, uint y, uint r)
	{
		var lease = Acquire();
		try
		{
			FillCircleCore(color, x, y, r);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	private void FillCircleCore(uint color, uint x, uint y, uint r)
	{
		if (x >= Width || y >= Height)
			return;

		uint x1 = r, y1 = 0, xChange = 1 - (r << 1), yChange = 0, radiusError = 0;
		while (x1 >= y1)
		{
			for (var i = x - x1; i <= x + x1; i++)
			{
				SetPixelCore(color, i, y + y1);
				SetPixelCore(color, i, y - y1);
			}

			for (var i = x - y1; i <= x + y1; i++)
			{
				SetPixelCore(color, i, y + x1);
				SetPixelCore(color, i, y - x1);
			}

			y1++;
			radiusError += yChange;
			yChange += 2;
			if ((radiusError << 1) + xChange <= 0)
				continue;

			x1--;
			radiusError += xChange;
			xChange += 2;
		}
	}

	public void DrawLine(uint color, uint x1, uint y1, uint x2, uint y2)
	{
		var lease = Acquire();
		try
		{
			DrawLineCore(color, x1, y1, x2, y2);
		}
		finally
		{
			lease?.Dispose();
		}
	}

	private void DrawLineCore(uint color, uint x1, uint y1, uint x2, uint y2)
	{
		var dx = x2 - x1;
		var dy = y2 - y1;
		if (dy == 0)
		{
			DrawHorizontalLine(color, dx, x1, y1);
			return;
		}

		if (dx == 0)
		{
			DrawVerticalLine(color, dy, x1, y1);
			return;
		}

		DrawDiagonalLine(color, dx, dy, x1, y1);
	}

	private void DrawHorizontalLine(uint color, uint dx, uint x, uint y)
	{
		for (var i = 0u; i < dx; i++)
			SetPixelCore(x + i, y, color);
	}

	private void DrawVerticalLine(uint color, uint dy, uint x, uint y)
	{
		for (var i = 0u; i < dy; i++)
			SetPixelCore(color, x, y + i);
	}

	private void DrawDiagonalLine(uint color, uint dx, uint dy, uint x1, uint y1)
	{
		var sdx = (uint)Math.Sign(dx);
		var sdy = (uint)Math.Sign(dy);
		var x = dy >> 1;
		var y = dx >> 1;
		var px = x1;
		var py = y1;

		if (dx >= dy)
		{
			for (var i = 0; i < dx; i++)
			{
				y += dy;
				if (y >= dx)
				{
					y -= dx;
					py += sdy;
				}
				px += sdx;
				SetPixelCore(color, px, py);
			}
		}
		else
		{
			for (var i = 0; i < dy; i++)
			{
				x += dx;
				if (x >= dy)
				{
					x -= dy;
					px += sdx;
				}
				py += sdy;
				SetPixelCore(color, px, py);
			}
		}
	}

	public void CopyFrameBuffer(FrameBuffer32 source)
	{
		var lease = AcquirePair(source, out var sourceLease);
		try
		{
			if (Buffer.Size != source.Buffer.Size)
				throw new ArgumentException("Framebuffer sizes must match.", nameof(source));

			Internal.MemoryCopy(Buffer.Address, source.Buffer.Address, Buffer.Size);
		}
		finally
		{
			try
			{
				sourceLease?.Dispose();
			}
			finally
			{
				lease?.Dispose();
			}
		}
	}

	public void ClearScreen(uint color)
	{
		var lease = Acquire();
		try
		{
			Internal.MemorySet(Buffer.Address, color, Buffer.Size);
		}
		finally
		{
			lease?.Dispose();
		}
	}
}
