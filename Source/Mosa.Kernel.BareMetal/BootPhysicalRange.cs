// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Validates firmware-supplied physical ranges before they are exposed as pointers.
/// A zero address is valid only for an absent optional pointer, never for a range.
/// </summary>
public static class BootPhysicalRange
{
	public const ulong X86AddressSpaceSize = 0x100000000UL;

	public static bool IsValid(ulong address, ulong size)
	{
		if (address == 0 || size == 0 || address > ulong.MaxValue - size)
			return false;
		return Mosa.Runtime.Pointer.Size != 4 || address + size <= X86AddressSpaceSize;
	}

	public static bool Overlaps(ulong firstStart, ulong firstSize, ulong secondStart, ulong secondSize)
	{
		if (!IsValid(firstStart, firstSize) || !IsValid(secondStart, secondSize))
			return true;
		return firstStart < secondStart + secondSize && secondStart < firstStart + firstSize;
	}
}
