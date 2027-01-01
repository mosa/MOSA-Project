// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Presents compositor frames to a platform-provided linear XRGB framebuffer.</summary>
internal sealed class LinearFramebufferDisplay : IDisplay
{
	private readonly ConstrainedPointer memory;
	private readonly LinearFramebufferLayout layout;

	public int Width => layout.Width;
	public int Height => layout.Height;

	private LinearFramebufferDisplay(ConstrainedPointer memory, LinearFramebufferLayout layout)
	{
		this.memory = memory;
		this.layout = layout;
	}

	public static bool TryCreate(out LinearFramebufferDisplay display)
	{
		display = null;
		var info = Platform.GetLinearFramebuffer();
		if (!info.IsValid())
			return false;
		var format = new RgbPixelFormat(info.RedShift, 8, info.GreenShift, 8, info.BlueShift, 8);
		var layout = new LinearFramebufferLayout((int)info.Width, (int)info.Height, info.Pitch, format);
		display = new LinearFramebufferDisplay(new ConstrainedPointer(info.Address, (uint)info.Size), layout);
		return true;
	}

	public void Present(Surface surface, Rectangle[] regions, int count)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		if (regions == null)
			throw new ArgumentNullException(nameof(regions));
		if (count < 0 || count > regions.Length)
			throw new ArgumentOutOfRangeException(nameof(count));
		for (var i = 0; i < count; i++)
		{
			var clipped = regions[i].Intersect(new Rectangle(0, 0, Width, Height))
				.Intersect(new Rectangle(0, 0, surface.Width, surface.Height));
			for (var y = clipped.Y; y < clipped.Y + clipped.Height; y++)
				for (var x = clipped.X; x < clipped.X + clipped.Width; x++)
					memory.Write32(layout.GetOffset(x, y), layout.Format.Convert(surface.GetPixel(x, y)));
		}
	}
}
