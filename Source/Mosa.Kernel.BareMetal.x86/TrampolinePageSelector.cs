// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.MultibootSpecification;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x86;

internal static class TrampolinePageSelector
{
	private const uint PageSize = 4096;
	private const uint SearchStart = 0x10000;
	private const uint SearchEnd = 0xA0000;

	internal static bool HasReservationCapacity(uint count, uint entrySize)
		=> entrySize != 0 && count < (PageSize - sizeof(uint)) / entrySize;

	internal static bool IsProtectedMappingConflict(uint candidate, uint virtualPage, uint physicalPage, bool present)
		=> candidate != 0 && (virtualPage == candidate || (present && physicalPage == candidate)) &&
			!(present && virtualPage == candidate && physicalPage == candidate);

	internal static bool TryFind(MultibootV2 multiboot, Pointer bootstrapStackFrame, ushort conventionalMemoryKiB, ushort ebdaSegment, out Pointer page)
		=> TryFindBelow(multiboot, bootstrapStackFrame, conventionalMemoryKiB, ebdaSegment, SearchEnd, out page);

	internal static bool TryFindBelow(MultibootV2 multiboot, Pointer bootstrapStackFrame, ushort conventionalMemoryKiB, ushort ebdaSegment, uint exclusiveUpperBound, out Pointer page)
	{
		page = Pointer.Zero;
		if (bootstrapStackFrame.IsNull || !multiboot.TryGetTag(6, out var map, out var mapSize) || mapSize < 8)
			return false;

		var entrySize = map.Load32();
		if (entrySize < 24 || map.Load32(4) != 0 || (mapSize - 8) % entrySize != 0)
			return false;

		var searchEnd = conventionalMemoryKiB * 1024u;
		if (searchEnd < SearchStart + PageSize)
			return false;
		if (searchEnd > SearchEnd)
			searchEnd = SearchEnd;
		if (exclusiveUpperBound < searchEnd)
			searchEnd = exclusiveUpperBound;

		if (ebdaSegment != 0)
		{
			var ebdaStart = (uint)ebdaSegment << 4;
			if (ebdaStart < SearchStart || ebdaStart > SearchEnd)
				return false;
			if (ebdaStart < searchEnd)
				searchEnd = ebdaStart;
		}

		searchEnd &= ~(PageSize - 1);
		// The entry stub places two 32-bit sentinel words above the saved frame.
		var lastSentinelByte = bootstrapStackFrame.ToUInt64() + 7;
		var minimumAddress = (lastSentinelByte / PageSize + 1) * PageSize;
		for (var end = searchEnd; end >= SearchStart + PageSize; end -= PageSize)
		{
			var start = end - PageSize;
			if (start < minimumAddress)
				break;
			if (!IsUnambiguouslyAvailable(map, mapSize, entrySize, start, end))
				continue;

			var candidate = new Pointer(start);
			if (!multiboot.IsRangeAvailableToKernel(candidate, PageSize) || OverlapsElfSections(multiboot, start, end))
				continue;

			page = candidate;
			return true;
		}

		return false;
	}

	private static bool OverlapsElfSections(MultibootV2 multiboot, uint start, uint end)
	{
		if (!multiboot.TryGetTag(9, out var data, out var size))
			return false;

		if (size < 12)
			return true;

		var count = data.Load32();
		var entrySize = data.Load32(4);
		if (count == 0 || (entrySize != 40 && entrySize != 64) || count > (size - 12) / entrySize || data.Load32(8) >= count)
			return true;

		for (var index = 0u; index < count; index++)
		{
			var section = data + 12 + index * entrySize;
			if ((section.Load32(8) & 2) == 0)
				continue;

			var address = entrySize == 40 ? section.Load32(12) : section.Load64(16);
			var length = entrySize == 40 ? section.Load32(20) : section.Load64(32);
			if (length > ulong.MaxValue - address || (entrySize == 40 && address + length > 0x100000000UL) ||
				(length != 0 && address < end && start < address + length))
				return true;
		}

		return false;
	}

	private static bool IsUnambiguouslyAvailable(Pointer map, uint mapSize, uint entrySize, uint start, uint end)
	{
		var hasContainingAvailableEntry = false;
		for (var offset = 8u; offset < mapSize; offset += entrySize)
		{
			var entry = map + offset;
			var entryStart = entry.Load64();
			var entryLength = entry.Load64(8);
			if (entryLength == 0 || entryLength > ulong.MaxValue - entryStart)
				return false;

			var entryEnd = entryStart + entryLength;
			if ((ulong)start >= entryEnd || entryStart >= end)
				continue;

			if (entry.Load32(16) != 1 || entryStart > start || entryEnd < end || hasContainingAvailableEntry)
				return false;

			hasContainingAvailableEntry = true;
		}

		return hasContainingAvailableEntry;
	}
}
