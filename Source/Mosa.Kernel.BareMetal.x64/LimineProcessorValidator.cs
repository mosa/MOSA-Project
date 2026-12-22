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
}
