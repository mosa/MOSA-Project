// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.ARM64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class LimineMemoryRangeTests
{
	[Theory]
	[InlineData(0x1000UL, 0x2000UL, 0x2000UL, 0x100000UL, 0x1000UL)]
	[InlineData(0x1001UL, 0x2FFFUL, 0x2000UL, 0x100000UL, 0x2000UL)]
	[InlineData(0UL, 0x2000UL, 0x1000UL, 0x100000UL, 0x1000UL)]
	public void SelectsAlignedRangeWithinRegion(ulong start, ulong length, ulong size, ulong offset, ulong expected)
	{
		Assert.True(LimineMemoryRange.TrySelect(start, length, size, offset, out var address));
		Assert.Equal(expected, address);
	}

	[Theory]
	[InlineData(0x1000UL, 0x1000UL, 0UL, 0x100000UL)]
	[InlineData(0x1000UL, 0x2000UL, 1UL, 0x100000UL)]
	[InlineData(0x1000UL, 0x2000UL, 0x1000UL, 0UL)]
	[InlineData(0x1000UL, 0x2000UL, 0x1000UL, 0x100001UL)]
	[InlineData(0x1001UL, 0x1FFEUL, 0x1000UL, 0x100000UL)]
	[InlineData(0UL, 0x1000UL, 0x1000UL, 0x100000UL)]
	[InlineData(ulong.MaxValue - 0xFFFUL, 0x1000UL, 0x1000UL, 0x100000UL)]
	[InlineData(0x2000UL, 0x1000UL, 0x1000UL, 0xFFFFFFFFFFFFF000UL)]
	[InlineData(0x1000UL, 0x1000UL, 0x1000UL, 0xFFFFFFFFFFFFE000UL)]
	public void RejectsInvalidOrOverflowingRanges(ulong start, ulong length, ulong size, ulong offset)
	{
		Assert.False(LimineMemoryRange.TrySelect(start, length, size, offset, out var address));
		Assert.Equal(0UL, address);
	}
}
