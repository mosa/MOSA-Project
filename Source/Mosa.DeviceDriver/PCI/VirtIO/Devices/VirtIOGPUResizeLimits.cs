// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.VirtIO.Devices;

internal static class VirtIOGPUResizeLimits
{
	internal const uint MaxDimension = 4096;
	internal const uint MaxPixels = 4096 * 2160;
	internal const uint Capacity = MaxPixels * 4;

	internal static bool Supports(uint width, uint height) =>
		width >= 320 && height >= 240 && width <= MaxDimension && height <= MaxDimension
		&& (ulong)width * height <= MaxPixels;
}
