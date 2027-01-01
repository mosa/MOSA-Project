// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Owns one contiguous DMA allocation in the permanent direct map.
/// Physical addresses are device addresses only on platforms without DMA
/// remapping; the caller must establish that platform precondition.
/// </summary>
[NoSafePoint]
internal sealed class DeviceMemoryOwner
{
	private readonly object sync = new object();
	private Pointer physicalAddress;
	private uint pageCount;
	private bool released;

	private DeviceMemoryOwner(Pointer physicalAddress, uint pageCount)
	{
		this.physicalAddress = physicalAddress;
		this.pageCount = pageCount;
	}

	public static DmaBuffer Allocate(uint size, uint alignment)
	{
		if (size == 0)
			throw new ArgumentOutOfRangeException(nameof(size));
		if (alignment == 0 || (alignment & (alignment - 1)) != 0 || alignment > Page.Size && alignment % Page.Size != 0)
			throw new ArgumentOutOfRangeException(nameof(alignment));
		var extent = ((ulong)size + Page.Size - 1) & ~((ulong)Page.Size - 1);
		if (extent == 0 || extent > uint.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(size));
		var byteCount = (uint)extent;
		var pages = byteCount / Page.Size;
		var pageAlignment = alignment <= Page.Size ? 1u : alignment / Page.Size;
		var physical = PageFrameAllocator.Allocate(pages, pageAlignment);
		if (physical.IsNull)
			throw new InvalidOperationException("Unable to allocate contiguous DMA frames");

		try
		{
			if (!Platform.IsDirectMapRangeWritable(physical, byteCount))
				throw new InvalidOperationException("DMA frames are outside the verified writable direct map");
			// The direct map is permanent. Clear every byte before the allocation
			// can become device-visible so stale ring/descriptor state is never used.
			var mapped = Platform.GetVirtualAddressFromPhysical(physical);
			Internal.MemorySet(mapped, 0, byteCount);
			var owner = new DeviceMemoryOwner(physical, pages);
			return new DmaBuffer(new ConstrainedPointer(mapped, byteCount), physical.ToUInt64(), size, alignment, byteCount, owner.Release);
		}
		catch
		{
			// The direct map remains valid, so failure before ownership publication
			// can safely return the frames.
			PageFrameAllocator.Release(physical, pages);
			throw;
		}
	}

	private void Release()
	{
		lock (sync)
		{
			if (released)
				return;
			// The caller must have quiesced and reset the device. The permanent
			// direct map remains valid and is not torn down with this allocation.
			PageFrameAllocator.Release(physicalAddress, pageCount);
			physicalAddress = Pointer.Zero;
			pageCount = 0;
			released = true;
		}
	}
}
