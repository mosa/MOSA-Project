// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.x64;

[Mosa.Runtime.NoSafePoint]
internal static class PageMappingVerifier
{
	private const ulong PhysicalAddressMask = 0x000FFFFFFFFFF000UL;

	internal static bool IsCanonical(ulong address, bool fiveLevelPaging)
	{
		var signBit = fiveLevelPaging ? 56 : 47;
		var upper = address >> signBit;
		return upper == 0 || upper == (ulong.MaxValue >> signBit);
	}

	internal static bool AllowsWrite(ulong entry) => (entry & 3UL) == 3UL;

	internal static bool AllowsExecute(ulong entry) => (entry & ((1UL << 63) | 1UL)) == 1UL;

	internal static ulong NextPageAfterLeaf(ulong page, int level)
	{
		var shift = 9 * (level - 1);
		return ((page >> shift) + 1) << shift;
	}

	internal static ulong SplitParentEntry(ulong tablePhysical, ulong entry)
	{
		return tablePhysical | 3UL | (entry & 4UL);
	}

	internal static ulong SplitChildEntry(ulong entry, int level, ulong index)
	{
		var pageSize = 1UL << (12 + 9 * (level - 1));
		var physicalBase = (entry & PhysicalAddressMask) & ~(pageSize - 1);
		var flags = entry & ~PhysicalAddressMask & ~(1UL << 7);
		var pat = (entry & (1UL << 12)) != 0;
		if (level == 3)
			flags |= (1UL << 7) | (pat ? 1UL << 12 : 0);
		else if (pat)
			flags |= 1UL << 7;
		return (physicalBase + index * (pageSize >> 9)) | flags;
	}

	internal static bool TryClassifyPhysicalLeaf(ulong entry, int level, ulong physicalAddress, ulong pat, out bool aliases, out bool uncached)
	{
		aliases = false;
		uncached = false;
		if (level < 1 || level > 3 || (physicalAddress & 0xFFFUL) != 0 ||
			physicalAddress > PhysicalAddressMask || (entry & 1UL) == 0 ||
			(level > 1 && (entry & (1UL << 7)) == 0))
			return false;

		var pageSize = 1UL << (12 + 9 * (level - 1));
		if (level > 1 && (entry & (pageSize - 1) & ~0x1FFFUL) != 0)
			return false;
		var physicalBase = (entry & PhysicalAddressMask) & ~(pageSize - 1);
		aliases = physicalAddress >= physicalBase && physicalAddress - physicalBase < pageSize;
		var patBit = level == 1 ? (entry >> 7) & 1 : (entry >> 12) & 1;
		var patIndex = (int)((patBit << 2) | ((entry >> 3) & 3));
		uncached = ((pat >> (patIndex * 8)) & 0xFF) == 0;
		return true;
	}

	internal static bool IsUncachedLeaf(ulong entry, int level, ulong virtualAddress, ulong physicalAddress, ulong pat)
	{
		if (!TryClassifyPhysicalLeaf(entry, level, physicalAddress & ~0xFFFUL, pat, out var aliases, out var uncached) ||
			!aliases || !uncached)
			return false;

		var pageSize = 1UL << (12 + 9 * (level - 1));
		var actual = ((entry & PhysicalAddressMask) & ~(pageSize - 1)) | (virtualAddress & (pageSize - 1));
		return actual == physicalAddress;
	}
}
