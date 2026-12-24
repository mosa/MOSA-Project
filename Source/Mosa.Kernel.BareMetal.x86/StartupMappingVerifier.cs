// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x86;

internal static class StartupMappingVerifier
{
	private const uint PageSize = 4096;
	private const uint AddressMask = 0xFFFFF000;
	private const uint PresentWritable = 3;
	private const uint CacheAndLargePageFlags = 0x98;

	internal static bool IsSupportedPagingMode(uint cr0, uint cr3, uint cr4, uint directory)
		=> directory != 0 && (directory & ~AddressMask) == 0 && (cr0 & 0x80000000u) != 0 &&
			(cr4 & (1u << 5)) == 0 && (cr3 & AddressMask) == directory;

	internal static bool IsTrampolineMappingVerified(Pointer directory, Pointer tables, uint page, uint cr0, uint cr3, uint cr4)
	{
		return page != 0 && (page & ~AddressMask) == 0 && directory.ToUInt64() <= uint.MaxValue &&
			IsSupportedPagingMode(cr0, cr3, cr4, directory.ToUInt32()) &&
			IsWritableIdentityRange(directory, tables, page, PageSize) &&
			(tables.Load32(page >> 10) & 4) == 0;
	}

	internal static bool ContainsPage(uint start, uint size, uint page)
		=> size != 0 && (ulong)page < (ulong)start + size && (ulong)page + PageSize > start;

	internal static bool IsProtectedMappingConflict(uint start, uint size, uint virtualPage, uint physicalPage, bool present)
		=> start != 0 && (ContainsPage(start, size, virtualPage) || (present && ContainsPage(start, size, physicalPage))) &&
			!(present && virtualPage == physicalPage);

	internal static bool IsAvailableScratchPage(Pointer directory, Pointer tables, uint page)
	{
		var directoryAddress = directory.ToUInt64();
		var tablesAddress = tables.ToUInt64();
		if (page == 0 || (page & ~AddressMask) != 0 || directoryAddress == 0 || tablesAddress == 0 ||
			directoryAddress > AddressMask || tablesAddress > AddressMask - 1023 * PageSize ||
			(directoryAddress & ~AddressMask) != 0 || (tablesAddress & ~AddressMask) != 0)
			return false;

		var index = page >> 22;
		var expectedTable = (uint)tablesAddress + index * PageSize;
		return (directory.Load32(index << 2) & (AddressMask | PresentWritable | CacheAndLargePageFlags)) == (expectedTable | PresentWritable) &&
			(tables.Load32(page >> 10) & 1) == 0;
	}

	internal static bool OverlapsFrames(uint start, uint size, uint frame, uint count)
		=> start != 0 && size != 0 && count != 0 && (ulong)frame < (ulong)start + size &&
			(ulong)start < (ulong)frame + (ulong)count * PageSize;

	internal static bool HasNoStartupAliases(Pointer directory, Pointer tables, uint trampoline, uint handoff, uint stack)
	{
		var directoryAddress = directory.ToUInt64();
		var tablesAddress = tables.ToUInt64();
		if (directoryAddress == 0 || tablesAddress == 0 || directoryAddress > AddressMask ||
			tablesAddress > AddressMask - 1023 * PageSize || (directoryAddress & (PageSize - 1)) != 0 ||
			(tablesAddress & (PageSize - 1)) != 0)
			return false;

		for (var index = 0u; index < 1024; index++)
		{
			var directoryEntry = directory.Load32(index << 2);
			if ((directoryEntry & 1) == 0)
				continue;

			var expectedTable = (uint)tablesAddress + index * PageSize;
			if ((directoryEntry & (AddressMask | PresentWritable | CacheAndLargePageFlags)) != (expectedTable | PresentWritable))
				return false;

			for (var slot = 0u; slot < 1024; slot++)
			{
				var entry = tables.Load32((index << 12) + (slot << 2));
				if ((entry & 1) == 0)
					continue;

				var physical = entry & AddressMask;
				var virtualPage = (index << 22) | (slot << 12);
				if (virtualPage != physical &&
					(ContainsPage(trampoline, PageSize, physical) || ContainsPage(handoff, ApStartup.HandoffSize, physical) ||
					ContainsPage(stack, ApStartup.StackSize, physical) || ContainsPage((uint)directoryAddress, PageSize, physical) ||
					ContainsPage((uint)tablesAddress, 1024 * PageSize, physical)))
					return false;
			}
		}

		return true;
	}

	internal static bool IsWritableIdentityRange(Pointer directory, Pointer tables, uint start, uint size)
	{
		var directoryAddress = directory.ToUInt64();
		var tablesAddress = tables.ToUInt64();
		var end = (ulong)start + size;
		if (size == 0 || end > 0x100000000UL || directoryAddress == 0 || tablesAddress == 0 ||
			directoryAddress > AddressMask || tablesAddress > AddressMask - 1023 * PageSize ||
			(directoryAddress & (PageSize - 1)) != 0 || (tablesAddress & (PageSize - 1)) != 0)
			return false;

		for (var page = (ulong)(start & AddressMask); page < end; page += PageSize)
		{
			var address = (uint)page;
			var directoryIndex = address >> 22;
			var directoryEntry = directory.Load32(directoryIndex << 2);
			var pageEntry = tables.Load32(address >> 10);
			var expectedTable = (uint)tablesAddress + directoryIndex * PageSize;
			if ((directoryEntry & (AddressMask | PresentWritable | CacheAndLargePageFlags)) != (expectedTable | PresentWritable) ||
				(pageEntry & (AddressMask | PresentWritable | CacheAndLargePageFlags)) != (address | PresentWritable))
				return false;
		}

		return true;
	}
}
