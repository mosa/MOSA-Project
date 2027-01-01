// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova;

public static class CpuInfo
{
	public static string FirmwareSummary => ProcessorInformation.IsAvailable
		? "Firmware CPUs: " + ProcessorInformation.FirmwareEnabled + " enabled / " + ProcessorInformation.FirmwareEntries + " entries"
		: "Firmware CPUs: unavailable";

	public static string OperatingSystemSummary => "OS CPUs: " + System.Environment.ProcessorCount + " online";

	public static ProcessorTopologyInfo GetProcessorTopology(int slot) => ProcessorInformation.GetTopology(slot);

	public static string ProcessorTopologySummary
	{
		get
		{
			var count = ProcessorInformation.TopologySlotCount;
			if (count == 0)
				return "CPU topology: unavailable";
			var physicalCores = 0;
			var maximumSiblings = 1;
			for (var slot = 0; slot < count; slot++)
			{
				var processor = ProcessorInformation.GetTopology(slot);
				var knownCore = processor.PackageId != ProcessorTopologyInfo.UnknownId &&
					processor.CoreId != ProcessorTopologyInfo.UnknownId;
				var firstInGroup = true;
				var siblings = 0;
				for (var previous = 0; previous < count; previous++)
				{
					var other = ProcessorInformation.GetTopology(previous);
					if (knownCore && other.PackageId == processor.PackageId && other.CoreId == processor.CoreId)
					{
						siblings++;
						if (previous < slot)
							firstInGroup = false;
					}
				}
				if (firstInGroup)
					physicalCores++;
				if (siblings > maximumSiblings)
					maximumSiblings = siblings;
			}

			var result = "CPU topology: " + count + " scheduling slots, " + physicalCores + " physical cores, up to "
				+ maximumSiblings + " siblings per core";
			for (var slot = 0; slot < count; slot++)
			{
				var processor = ProcessorInformation.GetTopology(slot);
				result += "\nslot " + slot + " APIC " + FormatId(processor.ApicId)
					+ " package " + FormatId(processor.PackageId) + " core " + FormatId(processor.CoreId)
					+ " sibling " + FormatId(processor.SiblingIndex) + " group " + FormatId(processor.SiblingGroup)
					+ " rank " + processor.PlacementRank + " type " + FormatCoreType(processor.CoreType)
					+ " L1D " + FormatCache(processor.L1DataCacheBytes)
					+ " L1I " + FormatCache(processor.L1InstructionCacheBytes)
					+ " L2 " + FormatCache(processor.L2CacheBytes);
			}
			return result;
		}
	}

	private static string FormatId(uint value) => value == ProcessorTopologyInfo.UnknownId ? "Unknown" : value.ToString();

	private static string FormatCoreType(byte value) => value == ProcessorTopologyInfo.UnknownCoreType ? "Unknown" : value.ToString();

	private static string FormatCache(ulong value) => value == ProcessorTopologyInfo.UnknownCacheSize ? "Unknown" : value.ToString() + "B";
}
