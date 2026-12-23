// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class BootloaderMemoryRangeTests
{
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
