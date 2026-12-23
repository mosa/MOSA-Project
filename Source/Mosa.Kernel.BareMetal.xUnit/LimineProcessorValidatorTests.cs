// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class LimineProcessorValidatorTests
{
	private static readonly MADTProcessor[] Processors =
	[
		new(0, false, 1, 21),
		new(7, false, 1, 22),
		new(8, false, 0, 23),
		new(9, false, 2, 24),
		new(10, true, 1, 25),
		new(255, false, 1, 26)
	];

	[Fact]
	public void AcceptsEachEnabledXapicOnlyOnce()
	{
		var seen = new bool[255];
		Assert.True(LimineProcessorValidator.TryAdd(Processors, seen, 0, 21, 0));
		Assert.True(LimineProcessorValidator.TryAdd(Processors, seen, 7, 22, 0));
		Assert.True(seen[0]);
		Assert.True(seen[7]);
		Assert.False(LimineProcessorValidator.TryAdd(Processors, seen, 7, 22, 0));
	}

	[Theory]
	[InlineData(8u, 23u, 0UL)]
	[InlineData(9u, 24u, 0UL)]
	[InlineData(10u, 25u, 0UL)]
	[InlineData(11u, 0u, 0UL)]
	[InlineData(255u, 26u, 0UL)]
	[InlineData(uint.MaxValue, 0u, 0UL)]
	[InlineData(7u, 22u, 1UL)]
	[InlineData(7u, 21u, 0UL)]
	[InlineData(7u, uint.MaxValue, 0UL)]
	public void RejectsUnsupportedOrReleasedProcessorsWithoutRecordingThem(uint id, uint uid, ulong gotoAddress)
	{
		var seen = new bool[255];
		Assert.False(LimineProcessorValidator.TryAdd(Processors, seen, id, uid, gotoAddress));
		Assert.DoesNotContain(seen, value => value);
	}

	[Fact]
	public void RejectsIdsOutsideProvidedStorage()
	{
		Assert.False(LimineProcessorValidator.TryAdd(Processors, new bool[1], 7, 22, 0));
	}

	[Fact]
	public void AssignsBspFirstAndSparseApicIdsDistinctSlots()
	{
		uint[] ids = [7, 254, 0, 3];
		Assert.True(LimineProcessorValidator.TryBuildSlotMap(ids, 0, out var slots));
		Assert.Equal(0, LimineProcessorValidator.GetSlot(slots, 0));
		Assert.Equal(1, LimineProcessorValidator.GetSlot(slots, 7));
		Assert.Equal(2, LimineProcessorValidator.GetSlot(slots, 254));
		Assert.Equal(3, LimineProcessorValidator.GetSlot(slots, 3));
		Assert.Equal(-1, LimineProcessorValidator.GetSlot(slots, 8));
		Assert.Equal(-1, LimineProcessorValidator.GetSlot(slots, 255));
		Assert.Equal(-1, LimineProcessorValidator.GetSlot(null, 0));
		Assert.Equal(new uint[] { 7, 254, 0, 3 }, ids);
	}

	[Fact]
	public void AcceptsMaximumSupportedInventory()
	{
		var ids = Enumerable.Range(0, 255).Select(id => (uint)id).ToArray();
		Assert.True(LimineProcessorValidator.TryBuildSlotMap(ids, 254, out var slots));
		Assert.Equal(0, LimineProcessorValidator.GetSlot(slots, 254));
		for (var id = 0u; id < 254; id++)
			Assert.Equal((int)id + 1, LimineProcessorValidator.GetSlot(slots, id));
	}

	[Fact]
	public void RejectsInvalidSlotInventoriesWithoutPublishingPartialMaps()
	{
		Assert.False(LimineProcessorValidator.TryBuildSlotMap(null, 0, out var slots));
		Assert.Null(slots);
		Assert.False(LimineProcessorValidator.TryBuildSlotMap([], 0, out slots));
		Assert.Null(slots);
		Assert.False(LimineProcessorValidator.TryBuildSlotMap([0, 7, 7], 0, out slots));
		Assert.Null(slots);
		Assert.False(LimineProcessorValidator.TryBuildSlotMap([1, 2], 0, out slots));
		Assert.Null(slots);
		Assert.False(LimineProcessorValidator.TryBuildSlotMap([0, 255], 0, out slots));
		Assert.Null(slots);
		Assert.False(LimineProcessorValidator.TryBuildSlotMap([0], 255, out slots));
		Assert.Null(slots);
		Assert.False(LimineProcessorValidator.TryBuildSlotMap(new uint[256], 0, out slots));
		Assert.Null(slots);
	}
}
