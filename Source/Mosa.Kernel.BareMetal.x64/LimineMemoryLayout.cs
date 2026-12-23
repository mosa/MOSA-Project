// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Kernel.BareMetal.x64;

/// <summary>
/// Selects disjoint managed-heap and DMA ranges from one usable Limine entry.
/// </summary>
public static class LimineMemoryLayout
{
	public const ulong MinimumPhysicalAddress = 16 * 1024 * 1024;

	public static bool TrySelect(ulong physicalAddress, ulong length, ulong directMapOffset, ulong heapSize,
		out ulong heapPhysicalAddress, out ulong heapCpuAddress, out ulong dmaPhysicalAddress, out ulong dmaLength)
	{
		heapPhysicalAddress = 0;
		heapCpuAddress = 0;
		dmaPhysicalAddress = 0;
		dmaLength = 0;
		if (length == 0 || heapSize < LimineDmaRange.PageSize || heapSize % LimineDmaRange.PageSize != 0 || heapSize > uint.MaxValue
			|| physicalAddress > ulong.MaxValue - (length - 1) || directMapOffset == 0)
			return false;

		var pageMask = (ulong)LimineDmaRange.PageSize - 1;
		if (physicalAddress > ulong.MaxValue - pageMask)
			return false;
		var start = (physicalAddress + pageMask) & ~pageMask;
		var end = (physicalAddress + length) & ~pageMask;
		if (start < MinimumPhysicalAddress)
			start = MinimumPhysicalAddress;
		if (start >= end || heapSize > end - start || start > ulong.MaxValue - heapSize)
			return false;
		if (start > ulong.MaxValue - directMapOffset || start + heapSize - 1 > ulong.MaxValue - directMapOffset)
			return false;

		heapPhysicalAddress = start;
		heapCpuAddress = start + directMapOffset;
		dmaPhysicalAddress = start + heapSize;
		dmaLength = end - dmaPhysicalAddress;
		return true;
	}
}
