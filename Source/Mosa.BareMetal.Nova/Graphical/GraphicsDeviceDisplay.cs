// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Graphics;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Adapts an initialized graphics device to completed compositor frames.</summary>
/// <remarks>
/// The caller must select a device whose framebuffer accepts the compositor's opaque ARGB pixel values.
/// Enable partial transfers only when the device correctly implements non-origin updates.
/// Presentation is serialized by the caller.
/// </remarks>
internal sealed class GraphicsDeviceDisplay : IDisplay
{
	private readonly IGraphicsDevice device;
	private readonly FrameBuffer32 framebuffer;
	private readonly bool requiresFullFrameTransfer;

	public int Width { get; }
	public int Height { get; }
	public ulong PixelsTransferred { get; private set; }

	public GraphicsDeviceDisplay(IGraphicsDevice device, int width, int height, bool requiresFullFrameTransfer)
	{
		this.device = device ?? throw new ArgumentNullException(nameof(device));
		if (width <= 0 || height <= 0)
			throw new ArgumentOutOfRangeException();
		this.requiresFullFrameTransfer = requiresFullFrameTransfer;
		device.SetMode((uint)width, (uint)height);
		framebuffer = device.FrameBuffer;
		if (framebuffer == null || framebuffer.Width != (uint)width || framebuffer.Height != (uint)height)
			throw new InvalidOperationException("The graphics device did not provide the requested framebuffer.");
		Width = width;
		Height = height;
	}

	public void Present(Surface surface, Rectangle[] regions, int count)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		if (regions == null)
			throw new ArgumentNullException(nameof(regions));
		if (count < 0 || count > regions.Length)
			throw new ArgumentOutOfRangeException(nameof(count));
		var bounds = new Rectangle(0, 0, Width, Height).Intersect(new Rectangle(0, 0, surface.Width, surface.Height));
		var changed = false;
		for (var i = 0; i < count; i++)
		{
			var region = regions[i].Intersect(bounds);
			changed |= !region.IsEmpty;
			for (var y = region.Y; y < region.Y + region.Height; y++)
				for (var x = region.X; x < region.X + region.Width; x++)
					framebuffer.SetPixel(surface.GetPixel(x, y), (uint)x, (uint)y);
		}
		if (!changed)
			return;
		if (requiresFullFrameTransfer)
		{
			device.Update(0, 0, (uint)Width, (uint)Height);
			PixelsTransferred += (ulong)(uint)Width * (uint)Height;
		}
		else
		{
			for (var i = 0; i < count; i++)
			{
				var region = regions[i].Intersect(bounds);
				if (!region.IsEmpty)
				{
					device.Update((uint)region.X, (uint)region.Y, (uint)region.Width, (uint)region.Height);
					PixelsTransferred += (ulong)(uint)region.Width * (uint)region.Height;
				}
			}
		}
	}
}
