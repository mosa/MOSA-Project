// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.x64;

[Mosa.Runtime.NoSafePoint]
internal static class MtrrVerifier
{
	internal static bool IsMemoryType(byte type) => type == 0 || type == 1 || type == 4 || type == 5 || type == 6;

	internal static bool AreAliasesDefinitelyUncached(byte mtrrType, ulong pat, uint aliases, uint patConflicts)
	{
		if (mtrrType != 0 || aliases == 0 || patConflicts > aliases)
			return false;
		for (var index = 0; index < 8; index++)
		{
			var type = (byte)(pat >> (index * 8));
			if (!IsMemoryType(type) && type != 7)
				return false;
		}
		return true;
	}

	internal static bool TryMatchVariableRange(ulong baseMsr, ulong maskMsr, int physicalBits, ulong address, out bool matches, out byte type)
	{
		matches = false;
		type = 0;
		if (physicalBits < 32 || physicalBits > 52 || address >= (1UL << physicalBits))
			return false;
		if ((maskMsr & 0x800UL) == 0)
			return true;

		var physicalMask = ((1UL << physicalBits) - 1) & ~0xFFFUL;
		type = (byte)baseMsr;
		if (!IsMemoryType(type) || (baseMsr & ~(physicalMask | 0xFFUL)) != 0 ||
			(maskMsr & ~(physicalMask | 0x800UL)) != 0)
			return false;

		var mask = maskMsr & physicalMask;
		var inverse = (~mask) & physicalMask;
		var size = inverse + 0x1000UL;
		var physicalBase = baseMsr & physicalMask;
		if ((size & (size - 1)) != 0 || (physicalBase & (size - 1)) != 0)
			return false;

		matches = (address & mask) == physicalBase;
		return true;
	}

	internal static bool TryResolveTypes(uint matchedTypes, byte defaultType, out byte type)
	{
		type = 0;
		if (!IsMemoryType(defaultType) || (matchedTypes & ~0x73U) != 0)
			return false;
		if (matchedTypes == 0)
		{
			type = defaultType;
			return true;
		}
		if ((matchedTypes & 1U) != 0)
			return true;
		if ((matchedTypes & (matchedTypes - 1)) == 0)
		{
			for (byte index = 1; index <= 6; index++)
			{
				if ((matchedTypes & (1U << index)) != 0)
				{
					type = index;
					return true;
				}
			}
		}
		if (matchedTypes == ((1U << 4) | (1U << 6)))
		{
			type = 4;
			return true;
		}
		return false;
	}
}
