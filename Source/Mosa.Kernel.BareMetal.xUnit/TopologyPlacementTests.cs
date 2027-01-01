// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class TopologyPlacementTests
{
	private static ProcessorTopologyInfo Processor(int slot, uint package, uint core, uint sibling) =>
		new(slot, (uint)slot, package, core, core, sibling, sibling, ProcessorTopologyInfo.UnknownCoreType,
			ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize);

	[Fact]
	public void EightThreadsBalanceAcrossFourDistinctCores()
	{
		var topology = Enumerable.Range(0, 4).Select(slot => Processor(slot, 0, (uint)slot, 0)).ToArray();
		var map = SchedulerDispatch.BuildCoreMap(topology, 4);
		var counts = new int[4];
		for (var index = 0; index < 8; index++)
			SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map);

		Assert.Equal(new[] { 2, 2, 2, 2 }, counts);
	}

	[Fact]
	public void DistinctCoresAreUsedBeforeTheirSiblings()
	{
		var topology = new[] { Processor(0, 0, 0, 0), Processor(1, 0, 0, 1), Processor(2, 0, 1, 0), Processor(3, 0, 1, 1) };
		var map = SchedulerDispatch.BuildCoreMap(topology, 4);
		var counts = new int[4];
		var first = SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map);
		var second = SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map);
		Assert.NotEqual(map[first], map[second]);
		var third = SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map);
		var fourth = SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map);
		Assert.Equal(4, new[] { first, second, third, fourth }.Distinct().Count());
		Assert.Equal(new[] { 1, 1, 1, 1 }, counts);
	}

	[Fact]
	public void SeventeenthThreadUsesSiblingOnSixteenCoreMap()
	{
		var topology = Enumerable.Range(0, 32).Select(slot => Processor(slot, 0, (uint)(slot / 2), (uint)(slot % 2))).ToArray();
		var map = SchedulerDispatch.BuildCoreMap(topology, 32);
		var counts = new int[32];
		var selected = Enumerable.Range(0, 17).Select(_ => SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map)).ToArray();

		Assert.Equal(16, selected.Take(16).Select(slot => map[slot]).Distinct().Count());
		Assert.Contains(map[selected[16]], selected.Take(16).Select(slot => map[slot]));
		Assert.Equal(17, selected.Distinct().Count());
	}

	[Fact]
	public void BusySiblingMakesItsPhysicalCoreBusy()
	{
		var topology = new[] { Processor(0, 0, 0, 0), Processor(1, 0, 0, 1), Processor(2, 0, 1, 0), Processor(3, 0, 1, 1) };
		var map = SchedulerDispatch.BuildCoreMap(topology, 4);
		var counts = new[] { 0, 1, 0, 0 };

		Assert.Equal(2, SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map));
	}

	[Fact]
	public void UnknownAndDifferentPackagesRemainDistinct()
	{
		var topology = new[] { Processor(0, 0, 0, 0), Processor(1, 1, 0, 0), ProcessorTopologyInfo.CreateUnknown(2, 2), ProcessorTopologyInfo.CreateUnknown(3, 3) };

		Assert.Equal(new[] { 0, 1, 2, 3 }, SchedulerDispatch.BuildCoreMap(topology, 4));
		Assert.Equal(new[] { 0, 1, 2, 3 }, SchedulerDispatch.BuildCoreMap(null, 4));
		Assert.Equal(new[] { 0, 1, 2 }, SchedulerDispatch.BuildCoreMap(topology, 3));
	}

	[Fact]
	public void RevokedSiblingIsNeitherSelectedNorCounted()
	{
		var topology = new[] { Processor(0, 0, 0, 0), Processor(1, 0, 0, 1), Processor(2, 0, 1, 0), Processor(3, 0, 1, 1) };
		var map = SchedulerDispatch.BuildCoreMap(topology, 4);
		var counts = new[] { 0, -1, 1, 1 };

		Assert.Equal(0, SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map));
		Assert.Equal(-1, counts[1]);
	}

	[Fact]
	public void ConcurrentReservationsBalanceAcrossPhysicalCores()
	{
		var topology = Enumerable.Range(0, 8).Select(slot => Processor(slot, 0, (uint)(slot / 2), (uint)(slot % 2))).ToArray();
		var map = SchedulerDispatch.BuildCoreMap(topology, 8);
		var counts = new int[8];
		Parallel.For(0, 32, _ => SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map));

		Assert.Equal(new[] { 8, 8, 8, 8 }, Enumerable.Range(0, 4).Select(core => counts[core * 2] + counts[core * 2 + 1]));
	}
}
