// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

/// <summary>
/// Validated Limine memory-map and higher-half direct-map information.
/// </summary>
internal struct LimineMemoryInfo
{
	public const ulong UsableMemoryType = 0;
	public const uint EntrySize = 24;

	public LimineMemoryInfo(ulong memoryMapResponse, ulong directMapResponse, ulong entryCount, ulong entries, ulong directMapOffset)
	{
		MemoryMapResponse = memoryMapResponse;
		DirectMapResponse = directMapResponse;
		EntryCount = entryCount;
		Entries = entries;
		DirectMapOffset = directMapOffset;
	}

	public ulong MemoryMapResponse { get; }
	public ulong DirectMapResponse { get; }
	public ulong EntryCount { get; }
	public ulong Entries { get; }
	public ulong DirectMapOffset { get; }

	public static bool TryRead(ulong request, out LimineMemoryInfo info, out string error)
	{
		info = default;
		error = null;
		if (request == 0)
		{
			error = "The Limine request address is null";
			return false;
		}

		var memoryMap = Read64(request + 88);
		var directMap = Read64(request + 136);
		if (memoryMap == 0 || directMap == 0)
		{
			error = "Limine memory-map or HHDM response is missing";
			return false;
		}

		var count = Read64(memoryMap + 8);
		var entries = Read64(memoryMap + 16);
		var offset = Read64(directMap + 8);
		if (count == 0 || count > uint.MaxValue / EntrySize || entries == 0 || offset == 0 || offset % LimineDmaRange.PageSize != 0)
		{
			error = "Limine memory-map or HHDM response is empty or misaligned";
			return false;
		}
		if (count > (ulong.MaxValue - entries) / sizeof(ulong))
		{
			error = "Limine memory-map entry array overflows";
			return false;
		}

		info = new LimineMemoryInfo(memoryMap, directMap, count, entries, offset);
		return true;
	}

	public bool TryReadEntry(ulong index, out ulong physicalAddress, out ulong length, out ulong type, out ulong cpuAddress)
	{
		physicalAddress = 0;
		length = 0;
		type = 0;
		cpuAddress = 0;
		if (index >= EntryCount)
			return false;

		var entry = Read64(Entries + index * sizeof(ulong));
		if (entry == 0 || entry > ulong.MaxValue - EntrySize)
			return false;
		physicalAddress = Read64(entry);
		length = Read64(entry + 8);
		type = Read64(entry + 16);
		if (physicalAddress > ulong.MaxValue - length || physicalAddress > ulong.MaxValue - DirectMapOffset)
			return false;
		cpuAddress = physicalAddress + DirectMapOffset;
		if (length != 0 && cpuAddress > ulong.MaxValue - (length - 1))
			return false;
		return true;
	}

	public bool TryGetCpuPointer(ulong physicalAddress, ulong length, out Pointer cpuPointer)
	{
		cpuPointer = Pointer.Zero;
		if (physicalAddress > ulong.MaxValue - DirectMapOffset)
			return false;
		var cpuAddress = physicalAddress + DirectMapOffset;
		if (length != 0 && cpuAddress > ulong.MaxValue - (length - 1))
			return false;
		cpuPointer = new Pointer(cpuAddress);
		return true;
	}

	public bool ContainsUsableRange(ulong physicalAddress, ulong length)
	{
		if (length == 0 || physicalAddress > ulong.MaxValue - (length - 1))
			return false;
		var end = physicalAddress + length;
		for (var index = 0UL; index < EntryCount; index++)
		{
			if (!TryReadEntry(index, out var start, out var size, out var type, out _) || type != UsableMemoryType || size == 0 || start > ulong.MaxValue - (size - 1))
				continue;
			var usableEnd = start + size;
			if (physicalAddress >= start && end <= usableEnd)
				return true;
		}
		return false;
	}

	private static ulong Read64(ulong address) => Native.Get32(address) | ((ulong)Native.Get32(address + 4) << 32);
}
