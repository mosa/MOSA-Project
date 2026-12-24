// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Processor counts reported by firmware, separate from the processors currently running the OS.
/// </summary>
public static class ProcessorInformation
{
	public static bool IsAvailable { get; private set; }

	public static int FirmwareEntries { get; private set; }

	private static ProcessorTopologyInfo[] topology;

	public static int FirmwareEnabled { get; private set; }

	/// <summary>Scheduler slots initialized by the platform, available before scheduler startup.</summary>
	public static int TopologySlotCount => topology?.Length ?? 0;

	public static ProcessorTopologyInfo GetTopology(int slot)
	{
		if (topology == null || slot < 0 || slot >= topology.Length)
			throw new System.ArgumentOutOfRangeException(nameof(slot));
		return topology[slot];
	}

	/// <summary>Initializes topology slots before the platform releases secondary processors.</summary>
	public static void InitializeTopology(int count)
	{
		if (count < 1 || count > 256)
			throw new System.ArgumentOutOfRangeException(nameof(count));
		topology = new ProcessorTopologyInfo[count];
		for (var slot = 0; slot < count; slot++)
			topology[slot] = ProcessorTopologyInfo.CreateUnknown(slot, ProcessorTopologyInfo.UnknownId);
	}

	/// <summary>Publishes one processor's topology before that processor enters the scheduler.</summary>
	public static void SetTopology(ProcessorTopologyInfo processor)
	{
		if (topology == null || processor.Slot < 0 || processor.Slot >= topology.Length)
			throw new System.ArgumentOutOfRangeException(nameof(processor));
		topology[processor.Slot] = processor;
	}

	public static void SetFirmwareCounts(int entries, int enabled)
	{
		FirmwareEntries = entries;
		FirmwareEnabled = enabled;
		IsAvailable = true;
	}
}
