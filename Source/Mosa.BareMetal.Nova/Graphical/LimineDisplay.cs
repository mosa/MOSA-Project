// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal sealed class LimineDisplay : IDisplay
{
	private readonly ConstrainedPointer memory;
	private readonly LinearFramebufferLayout layout;

	public int Width => layout.Width;
	public int Height => layout.Height;

	private LimineDisplay(ConstrainedPointer memory, LinearFramebufferLayout layout)
	{
		this.memory = memory;
		this.layout = layout;
	}

	public static bool TryCreate(out LimineDisplay display)
	{
		display = null;
		var response = Platform.GetBootFramebufferResponse();
		if (response.IsNull || response.Load64(8) == 0)
			return false;
		var list = response.LoadPointer(16);
		if (list.IsNull)
			return false;
		var framebuffer = list.LoadPointer();
		if (framebuffer.IsNull)
			return false;
		var address = framebuffer.LoadPointer();
		var width = framebuffer.Load64(8);
		var height = framebuffer.Load64(16);
		var pitch = framebuffer.Load64(24);
		var redBits = framebuffer.Load8(35);
		var redShift = framebuffer.Load8(36);
		var greenBits = framebuffer.Load8(37);
		var greenShift = framebuffer.Load8(38);
		var blueBits = framebuffer.Load8(39);
		var blueShift = framebuffer.Load8(40);
		if (address.IsNull || width == 0 || height == 0 || width > 16384 || height > 16384 ||
			pitch < width * 4 || pitch > uint.MaxValue || pitch * height > uint.MaxValue ||
			address.ToUInt64() > ulong.MaxValue - pitch * height || framebuffer.Load16(32) != 32 || framebuffer.Load8(34) != 1 ||
			!RgbPixelFormat.IsSupported(redShift, redBits, greenShift, greenBits, blueShift, blueBits))
			return false;
		var format = new RgbPixelFormat(redShift, redBits, greenShift, greenBits, blueShift, blueBits);
		var layout = new LinearFramebufferLayout((int)width, (int)height, (uint)pitch, format);
		display = new LimineDisplay(new ConstrainedPointer(address, layout.ByteLength), layout);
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
