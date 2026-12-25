// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM64;

public static class LimineBootMemory
{
	public static bool TrySelect(ulong request, ulong size, out ulong physicalAddress, out ulong directMapOffset)
	{
		physicalAddress = 0;
		directMapOffset = 0;

		if (request == 0 || (request & 7) != 0 || request > ulong.MaxValue - 144)
			return false;

		var memoryMap = new Pointer(request).Load64(88);
		var directMap = new Pointer(request).Load64(136);
		if (memoryMap == 0 || (memoryMap & 7) != 0 || memoryMap > ulong.MaxValue - 24 ||
			directMap == 0 || (directMap & 7) != 0 || directMap > ulong.MaxValue - 16)
			return false;

		var map = new Pointer(memoryMap);
		var count = map.Load64(8);
		var entries = map.Load64(16);
		var offset = new Pointer(directMap).Load64(8);
		if (count == 0 || count > 4096 || entries == 0 || (entries & 7) != 0 || entries > ulong.MaxValue - count * 8)
			return false;

		for (var index = 0UL; index < count; index++)
		{
			var entryAddress = new Pointer(entries + index * 8).Load64();
			if (entryAddress == 0 || (entryAddress & 7) != 0 || entryAddress > ulong.MaxValue - 24)
				return false;

			var entry = new Pointer(entryAddress);
			var start = entry.Load64();
			var length = entry.Load64(8);
			if (length == 0 || length > ulong.MaxValue - start)
				return false;
		}

		for (var index = 0UL; index < count; index++)
		{
			var entryAddress = new Pointer(entries + index * 8).Load64();
			var entry = new Pointer(entryAddress);
			if (entry.Load64(16) != 0 || !LimineMemoryRange.TrySelect(entry.Load64(), entry.Load64(8), size, offset, out var candidate))
				continue;

			var overlaps = false;
			for (var other = 0UL; other < count; other++)
			{
				if (other == index)
					continue;

				var otherEntry = new Pointer(new Pointer(entries + other * 8).Load64());
				var otherStart = otherEntry.Load64();
				var otherEnd = otherStart + otherEntry.Load64(8);
				if (candidate < otherEnd && otherStart < candidate + size)
				{
					overlaps = true;
					break;
				}
			}

			if (!overlaps)
			{
				physicalAddress = candidate;
				directMapOffset = offset;
				return true;
			}
		}

		return false;
	}
}
