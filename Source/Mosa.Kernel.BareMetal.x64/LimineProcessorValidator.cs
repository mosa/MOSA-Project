// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;

namespace Mosa.Kernel.BareMetal.x64;

internal static class LimineProcessorValidator
{
	internal static bool TryAdd(MADTProcessor[] processors, bool[] seen, uint id, uint processorUid, ulong gotoAddress)
	{
		if (id >= 255 || id >= seen.Length || seen[id] || gotoAddress != 0)
			return false;

		foreach (var processor in processors)
		{
			if (processor.Enabled && !processor.IsX2Apic && processor.ApicId == id && processor.ProcessorUid == processorUid)
			{
				seen[id] = true;
				return true;
			}
		}
		return false;
	}

	internal static bool TryBuildSlotMap(uint[] processorIds, uint bootstrapId, out int[] slots)
	{
		slots = null;
		if (processorIds == null || processorIds.Length == 0 || processorIds.Length > 255 || bootstrapId >= 255)
			return false;

		var candidate = new int[255];
		for (var index = 0; index < candidate.Length; index++)
			candidate[index] = -1;
		var nextSlot = 1;
		var foundBootstrap = false;
		foreach (var id in processorIds)
		{
			if (id >= 255 || candidate[id] != -1)
				return false;
			if (id == bootstrapId)
			{
				candidate[id] = 0;
				foundBootstrap = true;
			}
			else
				candidate[id] = nextSlot++;
		}
		if (!foundBootstrap)
			return false;
		slots = candidate;
		return true;
	}

	[Mosa.Runtime.NoSafePoint]
	internal static int GetSlot(int[] slots, uint apicId) => slots == null || apicId >= slots.Length ? -1 : slots[apicId];
}
