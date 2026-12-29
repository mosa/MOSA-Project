// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova;
using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class NovaCpuInfoTests
{
	[Fact]
	public void UnknownTopologySlotsAreCountedAsDistinctCores()
	{
		ProcessorInformation.InitializeTopology(4);
		for (var slot = 0; slot < 4; slot++)
		{
			ProcessorInformation.SetTopology(new ProcessorTopologyInfo(slot, (uint)slot, ProcessorTopologyInfo.UnknownId,
				ProcessorTopologyInfo.UnknownId, ProcessorTopologyInfo.UnknownId, ProcessorTopologyInfo.UnknownId,
				ProcessorTopologyInfo.UnknownId, ProcessorTopologyInfo.UnknownCoreType, ProcessorTopologyInfo.UnknownCacheSize,
				ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize));
		}

		var summary = CpuInfo.ProcessorTopologySummary;

		Assert.StartsWith("CPU topology: 4 scheduling slots, 4 physical cores, up to 1 siblings per core", summary);
		for (var slot = 0; slot < 4; slot++)
			Assert.Contains("\nslot " + slot + " APIC " + slot + " package Unknown core Unknown sibling Unknown", summary);
	}

	[Fact]
	public void NoSmtTopologyReportsOneCorePerSlot()
	{
		ProcessorInformation.InitializeTopology(4);
		for (var slot = 0; slot < 4; slot++)
		{
			ProcessorInformation.SetTopology(new ProcessorTopologyInfo(slot, (uint)slot, 0, (uint)slot, (uint)slot,
				0, (uint)slot, ProcessorTopologyInfo.UnknownCoreType, ProcessorTopologyInfo.UnknownCacheSize,
				ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize));
		}

		Assert.StartsWith("CPU topology: 4 scheduling slots, 4 physical cores, up to 1 siblings per core",
			CpuInfo.ProcessorTopologySummary);
	}

	[Fact]
	public void SmtTopologySummaryIncludesTheProcessorSlotFields()
	{
		ProcessorInformation.InitializeTopology(4);
		ProcessorInformation.SetTopology(CreateProcessor(0, 32, 0, 0));
		ProcessorInformation.SetTopology(CreateProcessor(1, 33, 0, 1));
		ProcessorInformation.SetTopology(CreateProcessor(2, 34, 1, 0));
		ProcessorInformation.SetTopology(CreateProcessor(3, 35, 1, 1));

		var summary = CpuInfo.ProcessorTopologySummary;

		Assert.StartsWith("CPU topology: 4 scheduling slots, 2 physical cores, up to 2 siblings per core", summary);
		Assert.Contains("\nslot 0 APIC 32 package 0 core 0 sibling 0 group 0 rank 0 type 1", summary);
		Assert.Contains("\nslot 1 APIC 33 package 0 core 0 sibling 1 group 0 rank 1 type 1", summary);
		Assert.Contains("\nslot 2 APIC 34 package 0 core 1 sibling 0 group 1 rank 0 type 1", summary);
		Assert.Contains("\nslot 3 APIC 35 package 0 core 1 sibling 1 group 1 rank 1 type 1", summary);
	}

	private static ProcessorTopologyInfo CreateProcessor(int slot, uint apicId, uint coreId, uint siblingIndex)
	{
		var siblingGroup = coreId;
		var placementRank = siblingIndex;
		return new ProcessorTopologyInfo(slot, apicId, 0, coreId, siblingGroup, siblingIndex, placementRank, 1,
			32, 32, 256);
	}
}
