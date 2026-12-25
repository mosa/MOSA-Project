// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class AlignmentTests
{
	[Theory]
	[InlineData(0L, 4096u, 0UL)]
	[InlineData(1L, 4096u, 4096UL)]
	[InlineData(4095L, 4096u, 4096UL)]
	[InlineData(4096L, 4096u, 4096UL)]
	[InlineData(4097L, 4096u, 8192UL)]
	[InlineData(4294967297L, 4096u, 4294971392UL)]
	[InlineData(7L, 3u, 9UL)]
	[InlineData(1L, uint.MaxValue, 4294967295UL)]
	[InlineData(-4096L, 4096u, 18446744073709547520UL)]
	public void AlignUpLongRoundsUpUsingUnsignedAddress(long address, uint alignment, ulong expected)
	{
		Assert.Equal(expected, Alignment.AlignUp(address, alignment));
	}

	[Theory]
	[InlineData(4097L, 12288L, 8192UL, 12288UL)]
	[InlineData(4096L, 8192L, 4096UL, 8192UL)]
	[InlineData(4097L, 8191L, 8192UL, 4096UL)]
	public void AvailableRangeIncludesOnlyCompletePages(long start, long end, ulong expectedStart, ulong expectedEnd)
	{
		const uint pageSize = 4096;

		Assert.Equal(expectedStart, Alignment.AlignUp(start, pageSize));
		Assert.Equal(expectedEnd, Alignment.AlignDown(end, pageSize));
	}

	[Theory]
	[InlineData(4097L, 8193L, 4096UL, 12288UL)]
	[InlineData(4096L, 8192L, 4096UL, 8192UL)]
	[InlineData(4097L, 4098L, 4096UL, 8192UL)]
	public void ReservedRangeIncludesEveryTouchedPage(long start, long end, ulong expectedStart, ulong expectedEnd)
	{
		const uint pageSize = 4096;

		Assert.Equal(expectedStart, Alignment.AlignDown(start, pageSize));
		Assert.Equal(expectedEnd, Alignment.AlignUp(end, pageSize));
	}
}
