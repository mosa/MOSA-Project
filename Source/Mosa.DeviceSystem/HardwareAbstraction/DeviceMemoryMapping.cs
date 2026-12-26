// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceSystem.HardwareAbstraction;

/// <summary>
/// Overflow-safe page rounding for device mappings.
/// </summary>
public static class DeviceMemoryMapping
{
	public static bool TryGetPageRange(ulong physicalAddress, ulong size, uint pageSize, out ulong alignedAddress, out ulong alignedSize, out uint offset)
	{
		alignedAddress = 0;
		alignedSize = 0;
		offset = 0;
		if (pageSize == 0 || (pageSize & (pageSize - 1)) != 0 || size == 0 || size > uint.MaxValue)
			return false;

		var pageMask = (ulong)pageSize - 1;
		alignedAddress = physicalAddress & ~pageMask;
		offset = (uint)(physicalAddress - alignedAddress);
		var lastByte = physicalAddress + size - 1;
		if (lastByte < physicalAddress)
			return false;
		var lastPage = lastByte & ~pageMask;
		if (lastPage - alignedAddress > uint.MaxValue - pageSize)
			return false;
		alignedSize = lastPage - alignedAddress + pageSize;
		return true;
	}
}
