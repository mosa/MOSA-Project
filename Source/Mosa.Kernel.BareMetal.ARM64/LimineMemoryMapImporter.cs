// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM64;

internal static class LimineMemoryMapImporter
{
	private const ulong PhysicalLimit = 64UL * 1024 * 1024 * 1024;
	private const uint PlatformReservations = 4;

	internal static uint GetEntryCount(ulong response) => ReadResponse(response, out _);

	private static uint ReadResponse(ulong response, out ulong entries)
	{
		if (response == 0 || (response & 7) != 0 || response > ulong.MaxValue - 24)
		{
			Debug.WriteLine("M1 E memory map.uninitialized arch=arm64");
			Debug.Fatal();
		}

		var map = new Pointer(response);
		var count = map.Load64(8);
		entries = map.Load64(16);
		if (count == 0 || count > 4096 || entries == 0 || (entries & 7) != 0 ||
			entries > ulong.MaxValue - count * 8)
		{
			Debug.WriteLine("M1 E memory map.capacity-invalid arch=arm64");
			Debug.Fatal();
		}

		return (uint)count;
	}

	internal static void Import(ulong response)
	{
		var count = ReadResponse(response, out var entries);
		var used = BootMemoryMap.GetBootMemoryMapEntryCount();
		var capacity = BootMemoryMap.MaximumEntries;
		if (used > capacity || PlatformReservations > capacity - used || count > capacity - used - PlatformReservations)
		{
			Debug.WriteLine("M1 E memory map.capacity-invalid arch=arm64");
			Debug.Fatal();
		}

		for (var index = 0UL; index < count; index++)
		{
			var address = new Pointer(entries + index * 8).Load64();
			if (address == 0 || (address & 7) != 0 || address > ulong.MaxValue - 24)
			{
				Debug.WriteLine("M1 E memory map.entry-invalid arch=arm64");
				Debug.Fatal();
			}

			var entry = new Pointer(address);
			var start = entry.Load64();
			var length = entry.Load64(8);
			if (length == 0 || length > ulong.MaxValue - start ||
				(entry.Load64(16) == 0 && start + length > PhysicalLimit))
			{
				Debug.WriteLine("M1 E memory map.range-invalid arch=arm64");
				Debug.Fatal();
			}
		}

		for (var index = 0UL; index < count; index++)
		{
			var entry = new Pointer(new Pointer(entries + index * 8).Load64());
			var start = entry.Load64();
			var length = entry.Load64(8);
			var available = entry.Load64(16) == 0;
			if (start >= PhysicalLimit)
				continue;

			if (length > PhysicalLimit - start)
				length = PhysicalLimit - start;

			BootMemoryMap.SetMemoryMap(new Pointer(start), length, available ? BootMemoryType.Available : BootMemoryType.Reserved);
			if (available)
				BootMemoryMap.SetPhysicalMemoryEnd(new Pointer(start + length));
		}
	}
}
