// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class X64ProcessorTopologyTests
{
	[Fact]
	public void DecodesSmtCoresFromApicShiftWidths()
	{
		var decoder = new ProcessorTopologyDecoder();
		Assert.True(decoder.AddLevel(1, 1, 2));
		Assert.True(decoder.AddLevel(2, 2, 4));

		for (uint apicId = 0; apicId < 4; apicId++)
		{
			Assert.True(decoder.TryGetTopology(apicId, out var package, out var core,
				out var group, out var sibling, out var rank, out var threadsPerCore));
			Assert.Equal(0u, package);
			Assert.Equal(apicId / 2, core);
			Assert.Equal(apicId / 2, group);
			Assert.Equal(apicId % 2, sibling);
			Assert.Equal(apicId % 2, rank);
			Assert.Equal(2u, threadsPerCore);
		}
	}

	[Fact]
	public void DecodesNoSmtAsDistinctPhysicalCores()
	{
		var decoder = new ProcessorTopologyDecoder();
		Assert.True(decoder.AddLevel(1, 0, 1));
		Assert.True(decoder.AddLevel(2, 2, 4));

		for (uint apicId = 0; apicId < 4; apicId++)
		{
			Assert.True(decoder.TryGetTopology(apicId, out _, out var core,
				out var group, out var sibling, out var rank, out var threadsPerCore));
			Assert.Equal(apicId, core);
			Assert.Equal(apicId, group);
			Assert.Equal(0u, sibling);
			Assert.Equal(0u, rank);
			Assert.Equal(1u, threadsPerCore);
		}
	}

	[Fact]
	public void RejectsInvalidOrIncompleteTopologyLevels()
	{
		var decoder = new ProcessorTopologyDecoder();
		Assert.False(decoder.AddLevel(1, 1, 0));
		Assert.False(decoder.AddLevel(1, 0, 2));
		Assert.True(decoder.AddLevel(1, 1, 2));
		Assert.False(decoder.AddLevel(2, 0, 4));
		Assert.False(decoder.TryGetTopology(0, out _, out _, out _, out _, out _, out _));
	}

	[Fact]
	public void IncompleteTopologyNeverInfersSiblingWidths()
	{
		var onlySmt = new ProcessorTopologyDecoder();
		Assert.True(onlySmt.AddLevel(1, 1, 2));
		Assert.False(onlySmt.TryGetTopology(3, out _, out _, out _, out _, out _, out _));

		var onlyCore = new ProcessorTopologyDecoder();
		Assert.True(onlyCore.AddLevel(2, 2, 4));
		Assert.False(onlyCore.TryGetTopology(3, out _, out _, out _, out _, out _, out _));
	}

	[Fact]
	public void RejectsInconsistentLevelsWithoutChangingAcceptedTopology()
	{
		var decoder = new ProcessorTopologyDecoder();
		Assert.True(decoder.AddLevel(1, 1, 2));
		Assert.False(decoder.AddLevel(1, 2, 4));
		Assert.False(decoder.AddLevel(2, 2, 3));
		Assert.True(decoder.AddLevel(2, 2, 4));
		Assert.False(decoder.AddLevel(3, 1, 4));
		Assert.True(decoder.TryGetTopology(3, out var package, out var core, out _, out var sibling, out _, out _));
		Assert.Equal(0u, package);
		Assert.Equal(1u, core);
		Assert.Equal(1u, sibling);
	}

	[Fact]
	public void UnknownTopologyUsesUniqueCorePerSlotAndUnknownCaches()
	{
		var first = ProcessorTopologyInfo.CreateUnknown(0, 7);
		var second = ProcessorTopologyInfo.CreateUnknown(1, 7);
		Assert.Equal(ProcessorTopologyInfo.UnknownId, first.PackageId);
		Assert.NotEqual(first.CoreId, second.CoreId);
		Assert.NotEqual(first.SiblingGroup, second.SiblingGroup);
		Assert.Equal(ProcessorTopologyInfo.UnknownCacheSize, first.L1DataCacheBytes);
		Assert.Equal(ProcessorTopologyInfo.UnknownCacheSize, first.L1InstructionCacheBytes);
		Assert.Equal(ProcessorTopologyInfo.UnknownCacheSize, first.L2CacheBytes);
	}

	[Fact]
	public void CalculatesCacheSizeAndChecksSharingAgainstCoreWidth()
	{
		var eax = 3u | (1u << 5) | (1u << 14);
		var ebx = 63u | (7u << 22);
		Assert.Equal(32768UL, ProcessorTopologyDiscovery.CacheSizeBytes(eax, ebx, 63));
		Assert.True(ProcessorTopologyDiscovery.IsPrivateCache(eax, 2));
		Assert.False(ProcessorTopologyDiscovery.IsPrivateCache(eax | (2u << 14), 2));
		Assert.Equal(0UL, ProcessorTopologyDiscovery.CacheSizeBytes(0, ebx, 63));
	}
}
