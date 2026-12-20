// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.VirtIO;

/// <summary>
/// Generic VirtIO split virtqueue implementation.
/// </summary>
public class VirtIOQueue
{
	public ushort Size { get; }

	public uint DescriptorSize { get; }

	public uint AvailableSize { get; }

	public uint UsedOffset { get; }

	public uint UsedSize { get; }

	public Pointer Buffer { get; }

	public uint BufferSize { get; }

	public VirtIOQueue(ushort size)
	{
		if (size == 0)
			throw new ArgumentOutOfRangeException(nameof(size));

		Size = size;
		DescriptorSize = 16u * size;
		AvailableSize = 6u + 2u * size;
		UsedOffset = Align(DescriptorSize + AvailableSize, 4);
		UsedSize = 6u + 8u * size;
		BufferSize = UsedOffset + UsedSize;
		Buffer = HAL.AllocateDmaMemory(BufferSize, 4096).Address;

		Internal.MemorySet(Buffer, 0, BufferSize);
	}

	public ushort Submit(Pointer request, uint requestLength, Pointer response, uint responseLength)
	{
		if (Size < 2)
			throw new InvalidOperationException("VirtIO request queue needs at least two descriptors");

		DescriptorWrite64(0, VirtIOQueueDescriptor.Phys, request.ToUInt64());
		DescriptorWrite32(0, VirtIOQueueDescriptor.Len, requestLength);
		DescriptorWrite16(0, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.HasNext);
		DescriptorWrite16(0, VirtIOQueueDescriptor.NextDescIdx, 1);

		DescriptorWrite64(1, VirtIOQueueDescriptor.Phys, response.ToUInt64());
		DescriptorWrite32(1, VirtIOQueueDescriptor.Len, responseLength);
		DescriptorWrite16(1, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.Write);

		var usedIndex = UsedRingRead16(VirtIOQueueUsedRing.Index);
		SetHead(0);
		return usedIndex;
	}

	public void SetHead(ushort head)
	{
		var availableIndex = AvailableRingRead16(VirtIOQueueAvailableRing.Index);
		AvailableRingWrite16(VirtIOQueueAvailableRing.Rings + (uint)(availableIndex % Size) * 2, head);
		AvailableRingWrite16(VirtIOQueueAvailableRing.Index, (ushort)(availableIndex + 1));
	}

	public void WaitForCompletion(ushort previousUsedIndex)
	{
		while (UsedRingRead16(VirtIOQueueUsedRing.Index) == previousUsedIndex)
			HAL.Yield();
	}

	public void DescriptorWrite16(uint descriptor, uint offset, ushort value)
	{
		Buffer.Store16(descriptor * 16 + offset, value);
	}

	public void DescriptorWrite32(uint descriptor, uint offset, uint value)
	{
		Buffer.Store32(descriptor * 16 + offset, value);
	}

	public void DescriptorWrite64(uint descriptor, uint offset, ulong value)
	{
		Buffer.Store64(descriptor * 16 + offset, value);
	}

	public ushort AvailableRingRead16(uint offset)
	{
		return Buffer.Load16(DescriptorSize + offset);
	}

	public void AvailableRingWrite16(uint offset, ushort value)
	{
		Buffer.Store16(DescriptorSize + offset, value);
	}

	public ushort UsedRingRead16(uint offset)
	{
		return Buffer.Load16(UsedOffset + offset);
	}

	public uint UsedRingRead32(uint offset)
	{
		return Buffer.Load32(UsedOffset + offset);
	}

	private static uint Align(uint value, uint alignment) => (value + alignment - 1) & ~(alignment - 1);
}
