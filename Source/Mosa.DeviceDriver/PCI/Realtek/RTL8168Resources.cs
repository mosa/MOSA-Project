// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.Realtek;

internal static class RTL8168Resources
{
	internal const int RegisterBarIndex = 2;
	internal const uint RegisterWindowSize = 0x100;
	internal const uint PageSize = 4096;

	internal static bool TrySelectRegisterBar(bool[] memoryBars, uint[] barSizes, out int barIndex, out int memoryRegionIndex)
	{
		barIndex = -1;
		memoryRegionIndex = -1;

		if (memoryBars == null || barSizes == null || memoryBars.Length <= RegisterBarIndex || barSizes.Length <= RegisterBarIndex
			|| !memoryBars[RegisterBarIndex] || barSizes[RegisterBarIndex] < RegisterWindowSize)
			return false;

		barIndex = RegisterBarIndex;
		memoryRegionIndex = 0;
		for (var i = 0; i < RegisterBarIndex; i++)
			if (memoryBars[i])
				memoryRegionIndex++;

		return true;
	}

	internal static bool TryGetRegisterMappingWindow(uint barAddress, uint barSize, out uint mappingAddress, out uint mappingSize, out uint registerOffset)
	{
		mappingAddress = 0;
		mappingSize = 0;
		registerOffset = 0;

		if (barAddress == 0 || barSize < RegisterWindowSize)
			return false;

		mappingAddress = barAddress & ~(PageSize - 1);
		registerOffset = barAddress - mappingAddress;
		var span = registerOffset + RegisterWindowSize;
		mappingSize = ((span + PageSize - 1) / PageSize) * PageSize;
		if (mappingSize > 2 * PageSize || (ulong)mappingAddress + mappingSize > (ulong)uint.MaxValue + 1)
		{
			mappingAddress = 0;
			mappingSize = 0;
			registerOffset = 0;
			return false;
		}

		return true;
	}
}
