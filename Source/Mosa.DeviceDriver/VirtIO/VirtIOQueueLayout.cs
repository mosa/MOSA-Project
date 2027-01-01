// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Calculates the sizes and alignments of a modern split virtqueue.
/// </summary>
public static class VirtIOQueueLayout
{
	public const uint DescriptorAlignment = 16;
	public const uint AvailableAlignment = 2;
	public const uint UsedAlignment = 4;
	public const ushort MaximumSize = 32768;

	public static uint DescriptorSize(ushort size) => CheckedSize(size) * 16u;

	public static uint AvailableSize(ushort size) => 6u + CheckedSize(size) * 2u;

	public static uint UsedSize(ushort size) => 6u + CheckedSize(size) * 8u;

	public static uint UsedOffset(ushort size) => Align(DescriptorSize(size) + AvailableSize(size), UsedAlignment);

	public static uint TotalSize(ushort size) => UsedOffset(size) + UsedSize(size);

	public static uint AvailableEventOffset(ushort size) => 4u + CheckedSize(size) * 2u;

	public static uint UsedEventOffset(ushort size) => 4u + CheckedSize(size) * 8u;

	public static bool IsValidSize(uint size) => size != 0 && size <= MaximumSize && (size & (size - 1)) == 0;

	private static uint CheckedSize(ushort size)
	{
		if (!IsValidSize(size))
			throw new ArgumentOutOfRangeException(nameof(size));

		return size;
	}

	private static uint Align(uint value, uint alignment) => (value + alignment - 1) & ~(alignment - 1);
}
