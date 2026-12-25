// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
internal static class BootloaderMemoryRange
{
	internal static bool IsFirmwareReadable(ulong type, ulong address, uint size)
	{
		if (size == 0 || address > ulong.MaxValue - size)
			return false;

		return type is 0 or 2 or 3 or 5 || (type == 1 && address >= 0xE0000 && address + size <= 0x100000);
	}

	internal static bool OverlapsOrInvalid(ulong start, ulong size, ulong regionStart, ulong regionSize)
	{
		if (size == 0 || start > ulong.MaxValue - size || regionSize > ulong.MaxValue - regionStart)
			return true;
		return regionSize != 0 && start < regionStart + regionSize && regionStart < start + size;
	}
}
