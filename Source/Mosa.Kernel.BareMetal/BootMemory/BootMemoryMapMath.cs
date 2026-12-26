// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.BootMemory;

/// <summary>
/// Allocation-free arithmetic for firmware memory-map imports and page allocation.
/// Ends are exclusive and remain full width even on 32-bit targets.
/// </summary>
public static class BootMemoryMapMath
{
	public static bool TryClipRange(ulong start, ulong size, int pointerSize, ulong physicalEnd,
		out ulong clippedStart, out ulong clippedSize)
	{
		clippedStart = start;
		clippedSize = size;
		if (size == 0 || start > ulong.MaxValue - size)
			return false;

		if (pointerSize == 4)
		{
			if (start >= BootPhysicalRange.X86AddressSpaceSize)
				return false;
			if (clippedSize > BootPhysicalRange.X86AddressSpaceSize - start)
				clippedSize = BootPhysicalRange.X86AddressSpaceSize - start;
		}
		else if (pointerSize != 8)
			return false;

		if (physicalEnd != 0)
		{
			if (start >= physicalEnd)
				return false;
			if (clippedSize > physicalEnd - start)
				clippedSize = physicalEnd - start;
		}
		return clippedSize != 0;
	}

	public static bool HasCapacity(uint existingEntries, uint requiredEntries, uint additionalEntries, uint capacity)
		=> existingEntries <= capacity && requiredEntries <= capacity - existingEntries &&
			additionalEntries <= capacity - existingEntries - requiredEntries;

	public static bool TryGetImportCapacity(uint platformEntries, uint firmwareEntries, bool usePlatformFallback,
		uint fixedPlatformEntries, uint capacity, out uint requiredEntries)
	{
		requiredEntries = 0;
		if (platformEntries > uint.MaxValue - firmwareEntries)
			return false;
		requiredEntries = platformEntries + firmwareEntries;
		var additional = fixedPlatformEntries + (usePlatformFallback ? 1u : 0u);
		if (additional < fixedPlatformEntries || requiredEntries > uint.MaxValue - additional)
			return false;
		requiredEntries += additional;
		return HasCapacity(0, requiredEntries, 0, capacity);
	}

	public static ulong GetPhysicalMemoryEnd(ulong currentEnd, ulong start, ulong size, bool available)
	{
		if (!available || size == 0 || start > ulong.MaxValue - size)
			return currentEnd;
		var end = start + size;
		return end > currentEnd ? end : currentEnd;
	}

	public static bool IsDeviceRangeAllowed(ulong address, ulong size, ulong forbiddenStart, ulong forbiddenSize)
	{
		if (address == 0 || size == 0 || address > ulong.MaxValue - size)
			return false;
		if (forbiddenSize == 0)
			return true;
		if (forbiddenStart > ulong.MaxValue - forbiddenSize)
			return false;
		var end = address + size;
		var forbiddenEnd = forbiddenStart + forbiddenSize;
		return end <= forbiddenStart || forbiddenEnd <= address;
	}

	public static bool TryGetTotalPages(ulong physicalEnd, uint pageSize, out uint totalPages)
	{
		totalPages = 0;
		if (pageSize == 0 || physicalEnd < pageSize)
			return false;
		var pages = physicalEnd / pageSize;
		if (pages == 0 || pages > uint.MaxValue)
			return false;
		totalPages = (uint)pages;
		return true;
	}

	public static bool TryGetAvailablePageRange(ulong start, ulong size, uint pageSize, uint totalPages,
		out uint firstPage, out uint pageCount)
		=> TryGetTrackedPageRange(start, size, pageSize, totalPages, true, out firstPage, out pageCount);

	public static bool TryGetReservedPageRange(ulong start, ulong size, uint pageSize, uint totalPages,
		out uint firstPage, out uint pageCount)
		=> TryGetTrackedPageRange(start, size, pageSize, totalPages, false, out firstPage, out pageCount);

	private static bool TryGetTrackedPageRange(ulong start, ulong size, uint pageSize, uint totalPages, bool available,
		out uint firstPage, out uint pageCount)
	{
		firstPage = 0;
		pageCount = 0;
		if (pageSize == 0 || size == 0 || totalPages == 0 || start > ulong.MaxValue - size)
			return false;
		var trackedEnd = (ulong)totalPages * pageSize;
		if (start >= trackedEnd)
			return false;
		var end = start + size;
		if (end > trackedEnd)
			end = trackedEnd;

		var first = available ? AlignUp(start, pageSize) : AlignDown(start, pageSize);
		var last = available ? AlignDown(end, pageSize) : AlignUp(end, pageSize);
		if (last <= first || last > trackedEnd)
			return false;
		var firstIndex = first / pageSize;
		var endIndex = last / pageSize;
		if (firstIndex >= totalPages || endIndex > totalPages)
			return false;
		firstPage = (uint)firstIndex;
		pageCount = (uint)endIndex - firstPage;
		return pageCount != 0;
	}

	private static ulong AlignDown(ulong value, uint alignment) => value - value % alignment;

	private static ulong AlignUp(ulong value, uint alignment)
	{
		var remainder = value % alignment;
		if (remainder == 0)
			return value;
		var increment = alignment - remainder;
		return value > ulong.MaxValue - increment ? ulong.MaxValue : value + increment;
	}
}
