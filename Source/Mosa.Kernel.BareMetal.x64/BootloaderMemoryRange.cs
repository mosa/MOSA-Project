// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
internal static class BootloaderMemoryRange
{
	internal static bool OverlapsOrInvalid(ulong start, ulong size, ulong regionStart, ulong regionSize)
	{
		if (size == 0 || start > ulong.MaxValue - size || regionSize > ulong.MaxValue - regionStart)
			return true;
		return regionSize != 0 && start < regionStart + regionSize && regionStart < start + size;
	}
}
