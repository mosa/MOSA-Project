// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.ARM64;

internal static class LimineMemoryRange
{
	internal static bool TrySelect(ulong start, ulong length, ulong size, ulong directMapOffset, out ulong physicalAddress)
	{
		const ulong pageMask = 4095;
		physicalAddress = 0;

		if (size == 0 || (size & pageMask) != 0 || directMapOffset == 0 || (directMapOffset & pageMask) != 0 ||
			length == 0 || length > ulong.MaxValue - start || start > ulong.MaxValue - pageMask)
			return false;

		var candidate = (start + pageMask) & ~pageMask;
		var end = start + length;
		if (candidate == 0)
			candidate = pageMask + 1;

		if (candidate > end || size > end - candidate || candidate > ulong.MaxValue - directMapOffset)
			return false;

		var mapped = candidate + directMapOffset;
		if (size > ulong.MaxValue - mapped)
			return false;

		physicalAddress = candidate;
		return true;
	}
}
