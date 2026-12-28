// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

internal static class LimineFramebufferModes
{
	private const ulong MaximumFramebuffers = 64;
	private const ulong MaximumModes = 4096;

	private static bool ValidRange(ulong address, ulong length) => address != 0 && (address & 7) == 0 && length <= ulong.MaxValue - address;

	internal static bool TryGetFramebuffers(Pointer response, out Pointer list, out ulong count)
	{
		list = Pointer.Zero;
		count = 0;
		if (!ValidRange(response.ToUInt64(), 24) || response.Load64() < 1)
			return false;

		count = response.Load64(8);
		var address = response.Load64(16);
		if (count == 0 || count > MaximumFramebuffers || !ValidRange(address, count * 8))
			return false;

		list = new Pointer(address);
		return true;
	}

	internal static bool TryGetModes(Pointer framebuffers, ulong index, out Pointer modes, out ulong count)
	{
		modes = Pointer.Zero;
		count = 0;
		var framebufferAddress = framebuffers.Load64((int)(index * 8));
		if (!ValidRange(framebufferAddress, 80))
			return false;

		var framebuffer = new Pointer(framebufferAddress);
		count = framebuffer.Load64(64);
		var address = framebuffer.Load64(72);
		if (count > MaximumModes || (count != 0 && !ValidRange(address, count * 8)))
			return false;

		modes = new Pointer(address);
		return true;
	}

	internal static bool TryGetMode(Pointer modes, ulong index, out ulong width, out ulong height, out ushort bpp)
	{
		width = 0;
		height = 0;
		bpp = 0;
		var address = modes.Load64((int)(index * 8));
		if (!ValidRange(address, 34))
			return false;

		var mode = new Pointer(address);
		width = mode.Load64(8);
		height = mode.Load64(16);
		bpp = mode.Load16(24);
		return width != 0 && height != 0 && bpp != 0;
	}
}
