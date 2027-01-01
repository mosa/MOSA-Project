// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.BootMemory;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class BootMemoryMapMathTests
{
	[Theory]
	[InlineData(0u, 2u, 2u, 4u, true)]
	[InlineData(0u, 3u, 2u, 4u, false)]
	[InlineData(1u, 1u, 2u, 4u, true)]
	[InlineData(1u, 2u, 2u, 4u, false)]
	[InlineData(5u, 0u, 0u, 4u, false)]
	public void CapacityPreflightIncludesExistingAndPlatformEntries(uint existing, uint required, uint additional, uint capacity, bool expected)
		=> Assert.Equal(expected, BootMemoryMapMath.HasCapacity(existing, required, additional, capacity));

	[Theory]
	[InlineData(0x1000UL, 0UL, 4, 0UL, false, 0x1000UL, 0UL)]
	[InlineData(0x100000000UL, 0x1000UL, 4, 0UL, false, 0x100000000UL, 0x1000UL)]
	[InlineData(0xFFFFFFFFUL, 2UL, 4, 0UL, true, 0xFFFFFFFFUL, 1UL)]
	[InlineData(0x200000UL, 0x1000UL, 4, 0x200000UL, false, 0x200000UL, 0x1000UL)]
	[InlineData(0x1000UL, 0x2000UL, 4, 0x2000UL, true, 0x1000UL, 0x1000UL)]
	[InlineData(0x1000UL, 0x2000UL, 8, 0UL, true, 0x1000UL, 0x2000UL)]
	public void ClippingHandlesEmptyPointerWidthAndPhysicalEndCases(ulong start, ulong size, int pointerSize, ulong physicalEnd,
		bool expected, ulong expectedStart, ulong expectedSize)
	{
		Assert.Equal(expected, BootMemoryMapMath.TryClipRange(start, size, pointerSize, physicalEnd, out var actualStart, out var actualSize));
		Assert.Equal(expectedStart, actualStart);
		Assert.Equal(expected ? expectedSize : size, actualSize);
	}

	[Fact]
	public void RangeEndingAtFourGiBIncludesFinalPageWithoutPointerWrap()
	{
		Assert.True(BootMemoryMapMath.TryGetTotalPages(0x100000000UL, 0x1000, out var totalPages));
		Assert.Equal(0x100000u, totalPages);
		Assert.True(BootMemoryMapMath.TryGetAvailablePageRange(0xFFFFF000UL, 0x1000, 0x1000, totalPages, out var first, out var count));
		Assert.Equal(0xFFFFFu, first);
		Assert.Equal(1u, count);
		Assert.Equal(totalPages - 1, first + count - 1);
	}

	[Theory]
	[InlineData(0x1001UL, 0x3000UL, true, 2u, 2u)]
	[InlineData(0x1001UL, 0x3000UL, false, 1u, 4u)]
	[InlineData(0x1000UL, 0x1000UL, true, 1u, 1u)]
	[InlineData(0x1000UL, 0x1000UL, false, 1u, 1u)]
	public void PageRoundingMovesOutwardOnlyForReservedRanges(ulong start, ulong size, bool available, uint expectedFirst, uint expectedCount)
	{
		var result = available
			? BootMemoryMapMath.TryGetAvailablePageRange(start, size, 0x1000, 0x100000, out var first, out var count)
			: BootMemoryMapMath.TryGetReservedPageRange(start, size, 0x1000, 0x100000, out first, out count);
		Assert.True(result);
		Assert.Equal(expectedFirst, first);
		Assert.Equal(expectedCount, count);
	}

	[Fact]
	public void ReservedRangeEndingAtFourGiBDoesNotWrap()
	{
		Assert.True(BootMemoryMapMath.TryGetReservedPageRange(0xFFFFF001UL, 0xFFF, 0x1000, 0x100000, out var first, out var count));
		Assert.Equal(0xFFFFFu, first);
		Assert.Equal(1u, count);
	}

	[Fact]
	public void ReservedRangeAboveTrackedMemoryIsDistinguishableFromOverlap()
	{
		Assert.False(BootMemoryMapMath.TryGetReservedPageRange(0x20000000000UL, 0x1000, 0x1000, 0x100000, out _, out _));
		Assert.True(BootMemoryMapMath.TryGetReservedPageRange(0xFFFFF000UL, 0x2000, 0x1000, 0x100000, out var first, out var count));
		Assert.Equal(0xFFFFFu, first);
		Assert.Equal(1u, count);
	}

	[Theory]
	[InlineData(0UL, 0x1000UL, 0x1000UL, 0x1000UL, false)]
	[InlineData(0x2000UL, 0UL, 0x1000UL, 0x1000UL, false)]
	[InlineData(0x1000UL, 0x1000UL, 0x1000UL, 0x1000UL, false)]
	[InlineData(0x1800UL, 0x1000UL, 0x1000UL, 0x1000UL, false)]
	[InlineData(0x1000UL, 0x1000UL, 0x2000UL, 0x1000UL, true)]
	[InlineData(0x3000UL, 0x1000UL, 0x1000UL, 0x1000UL, true)]
	[InlineData(0xFEB00E00UL, 0x1000UL, 0x1000UL, 0x1000UL, true)]
	public void DeviceRangeAuthorizationRejectsOnlyForbiddenOverlaps(ulong address, ulong size,
		ulong forbiddenStart, ulong forbiddenSize, bool expected)
		=> Assert.Equal(expected, BootMemoryMapMath.IsDeviceRangeAllowed(address, size, forbiddenStart, forbiddenSize));

	[Fact]
	public void DeviceRangeAuthorizationRejectsOverflow()
	{
		Assert.False(BootMemoryMapMath.IsDeviceRangeAllowed(ulong.MaxValue - 0xFFF, 0x2000, 0, 0));
		Assert.False(BootMemoryMapMath.IsDeviceRangeAllowed(0x2000, 0x1000, ulong.MaxValue - 0xFFF, 0x2000));
	}

	[Fact]
	public void PhysicalMemoryEndUsesHighestAvailableRangeNotMemUpper()
	{
		var end = BootMemoryMapMath.GetPhysicalMemoryEnd(0, 0x100000, 0x100000, true);
		end = BootMemoryMapMath.GetPhysicalMemoryEnd(end, 0x20000000, 0x1000, true);
		end = BootMemoryMapMath.GetPhysicalMemoryEnd(end, 0x30000000, 0x1000, false);
		Assert.Equal(0x20001000UL, end);
		Assert.Equal(end, BootMemoryMapMath.GetPhysicalMemoryEnd(end, 0x1000, 0x1000, false));
	}

	[Theory]
	[InlineData(0u, 3u, false, 2u, 5u, true)]
	[InlineData(0u, 3u, false, 2u, 4u, false)]
	[InlineData(2u, 3u, true, 2u, 8u, true)]
	[InlineData(2u, 3u, true, 2u, 7u, false)]
	[InlineData(0u, 3u, false, 4u, 7u, true)]
	[InlineData(0u, 3u, false, 4u, 6u, false)]
	[InlineData(uint.MaxValue, 1u, false, 2u, uint.MaxValue, false)]
	public void ImportCapacityMatchesSelectedSources(uint platformEntries, uint firmwareEntries, bool fallback,
		uint fixedEntries, uint capacity, bool expected)
	{
		var actual = BootMemoryMapMath.TryGetImportCapacity(platformEntries, firmwareEntries, fallback,
			fixedEntries, capacity, out var required);
		Assert.Equal(expected, actual);
		if (expected)
			Assert.Equal(platformEntries + firmwareEntries + fixedEntries + (fallback ? 1u : 0u), required);
	}

	[Fact]
	public void SignedAlignmentRoundsUpInsteadOfDown()
	{
		Assert.Equal(0x2000UL, Alignment.AlignUp(0x1001L, 0x1000u));
		Assert.Equal(0x1000UL, Alignment.AlignUp(0x1000L, 0x1000u));
	}
}
