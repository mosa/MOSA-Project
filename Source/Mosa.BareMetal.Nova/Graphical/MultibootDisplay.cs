// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Presentation to a Multiboot-provided 32-bit RGB linear framebuffer.</summary>
internal sealed class MultibootDisplay : IDisplay
{
	private readonly ConstrainedPointer memory;
	private readonly uint offset;
	private readonly LinearFramebufferLayout layout;

	public int Width => layout.Width;
	public int Height => layout.Height;

	private MultibootDisplay(ConstrainedPointer memory, uint offset, LinearFramebufferLayout layout)
	{
		this.memory = memory;
		this.offset = offset;
		this.layout = layout;
	}

	public static bool TryCreate(out MultibootDisplay display)
	{
		display = null;
		if (!Multiboot.IsAvailable || !Multiboot.V2.TryGetTag(8, out var data, out var length) || length < 30)
			return false;

		var address = data.Load64();
		var pitch = data.Load32(8);
		var width = data.Load32(12);
		var height = data.Load32(16);
		var redShift = data.Load8(24);
		var redBits = data.Load8(25);
		var greenShift = data.Load8(26);
		var greenBits = data.Load8(27);
		var blueShift = data.Load8(28);
		var blueBits = data.Load8(29);
		if (address == 0 || width == 0 || height == 0 || width > 16384 || height > 16384
			|| data.Load8(20) != 32 || data.Load8(21) != 1 || pitch < (ulong)width * 4
			|| !RgbPixelFormat.IsSupported(redShift, redBits, greenShift, greenBits, blueShift, blueBits))
			return false;

		const ulong pageSize = 4096;
		var start = address & ~(pageSize - 1);
		var offset = address - start;
		var bytes = (ulong)pitch * height;
		if (offset != 0 || bytes > uint.MaxValue - (pageSize - 1))
			return false;
		var size = (offset + bytes + pageSize - 1) & ~(pageSize - 1);
		if (start >= 0x100000000UL || size > 0x100000000UL - start)
			return false;

		var memory = HAL.GetPhysicalMemory(data.LoadPointer(), (uint)size);
		if (memory.Address.IsNull)
			return false;
		var format = new RgbPixelFormat(redShift, redBits, greenShift, greenBits, blueShift, blueBits);
		var layout = new LinearFramebufferLayout((int)width, (int)height, pitch, format);
		display = new MultibootDisplay(memory, (uint)offset, layout);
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
					memory.Write32(offset + layout.GetOffset(x, y), layout.Format.Convert(surface.GetPixel(x, y)));
		}
	}
}
