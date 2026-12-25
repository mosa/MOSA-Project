// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class BootloaderMemoryRangeTests
{
	[Theory]
	[InlineData(1UL, 0xFE300UL, 36u, true)]
	[InlineData(1UL, 0xE0000UL, 0x20000u, true)]
	[InlineData(1UL, 0xFFFFFUL, 1u, true)]
	[InlineData(1UL, 0xFFFFFUL, 2u, false)]
	[InlineData(1UL, 0xDFFFFUL, 2u, false)]
	[InlineData(1UL, 0xFEE00000UL, 36u, false)]
	[InlineData(0UL, 0x100000UL, 36u, true)]
	[InlineData(2UL, 0x100000UL, 36u, true)]
	[InlineData(3UL, 0x100000UL, 36u, true)]
	[InlineData(5UL, 0x100000UL, 36u, true)]
	[InlineData(4UL, 0xFE300UL, 36u, false)]
	[InlineData(6UL, 0xFE300UL, 36u, false)]
	[InlineData(1UL, 0xFE300UL, 0u, false)]
	[InlineData(0UL, ulong.MaxValue, 1u, false)]
	public void FirmwareReadsAllowReservedBiosRomButNotArbitraryReservedMemory(ulong type, ulong address, uint size, bool expected)
	{
		Assert.Equal(expected, BootloaderMemoryRange.IsFirmwareReadable(type, address, size));
	}

	[Theory]
	[InlineData(0x1000UL, 0x1000UL, 0x2000UL, 0x1000UL, false)]
	[InlineData(0x2000UL, 0x1000UL, 0x1000UL, 0x1000UL, false)]
	[InlineData(0x1FFFUL, 2UL, 0x2000UL, 0x1000UL, true)]
	[InlineData(0x2000UL, 1UL, 0x2000UL, 0x1000UL, true)]
	[InlineData(0x1000UL, 0x3000UL, 0x2000UL, 0x1000UL, true)]
	[InlineData(0x2000UL, 0x1000UL, 0x2000UL, 0UL, false)]
	[InlineData(0x2000UL, 0UL, 0x2000UL, 0x1000UL, true)]
	[InlineData(ulong.MaxValue, 1UL, 0x2000UL, 0x1000UL, true)]
	[InlineData(0x2000UL, 0x1000UL, ulong.MaxValue, 1UL, true)]
	public void ChecksOverlapAndRejectsOverflow(ulong start, ulong size, ulong regionStart, ulong regionSize, bool expected)
	{
		Assert.Equal(expected, BootloaderMemoryRange.OverlapsOrInvalid(start, size, regionStart, regionSize));
	}
}
