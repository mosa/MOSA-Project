// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.HardwareAbstraction;

/// <summary>
/// Overflow-safe address-range validation shared by device and DMA mappings.
/// </summary>
public static class DeviceAddressRange
{
	public static bool TryValidate(ulong address, ulong size, ulong addressLimit, out ulong lastByte)
	{
		lastByte = 0;
		if (size == 0 || address > addressLimit || size - 1 > addressLimit - address)
			return false;
		lastByte = address + size - 1;
		return true;
	}

	public static ulong GetPointerLimit(int pointerSize)
	{
		if (pointerSize == 4)
			return uint.MaxValue;
		if (pointerSize == 8)
			return ulong.MaxValue;
		throw new System.ArgumentOutOfRangeException(nameof(pointerSize));
	}
}
