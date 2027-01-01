// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.x64;

internal static class AcpiShutdownTables
{
	internal static bool TryGetSleepTypes(byte[] dsdt, out ushort typeA, out ushort typeB)
	{
		typeA = typeB = 0;
		var found = false;
		for (var offset = 36; offset + 8 < dsdt.Length; offset++)
		{
			// Only explicit root names are safe to recognize without an AML interpreter.
			if (dsdt[offset] != 0x08 || dsdt[offset + 1] != '\\' || dsdt[offset + 2] != '_' ||
				dsdt[offset + 3] != 'S' || dsdt[offset + 4] != '5' || dsdt[offset + 5] != '_' || dsdt[offset + 6] != 0x12)
				continue;

			if (found)
				return false;

			var start = offset + 7;
			var extra = dsdt[start] >> 6;
			if (start + extra + 2 > dsdt.Length)
				return false;

			var length = extra == 0 ? dsdt[start] & 0x3F : dsdt[start] & 0x0F;
			for (var index = 1; index <= extra; index++)
				length |= dsdt[start + index] << (4 + (index - 1) * 8);

			if (length < extra + 4 || length > dsdt.Length - start)
				return false;

			var position = start + extra + 1;
			var end = start + length;
			if (dsdt[position++] < 2 || !TryReadInteger(dsdt, ref position, end, out var a) ||
				!TryReadInteger(dsdt, ref position, end, out var b) || a > 7 || b > 7)
				return false;

			typeA = (ushort)(a << 10);
			typeB = (ushort)(b << 10);
			found = true;
		}

		return found;
	}

	private static bool TryReadInteger(byte[] data, ref int position, int end, out uint value)
	{
		value = 0;
		if (position >= end)
			return false;

		var opcode = data[position++];
		if (opcode is 0 or 1)
		{
			value = opcode;
			return true;
		}

		var width = opcode switch { 0x0A => 1, 0x0B => 2, 0x0C => 4, _ => 0 };
		if (width == 0 || width > end - position)
			return false;

		for (var index = 0; index < width; index++)
			value |= (uint)data[position++] << (index * 8);

		return true;
	}

	internal static uint Read32(byte[] table, int offset) => (uint)table[offset] | (uint)table[offset + 1] << 8 |
		(uint)table[offset + 2] << 16 | (uint)table[offset + 3] << 24;

	internal static ulong Read64(byte[] table, int offset) => Read32(table, offset) | (ulong)Read32(table, offset + 4) << 32;

	internal static bool TryGetControlPort(byte[] fadt, int legacyOffset, int extendedOffset, out ushort port)
	{
		port = 0;
		var address = (ulong)Read32(fadt, legacyOffset);
		if (fadt.Length >= extendedOffset + 12 && Read64(fadt, extendedOffset + 4) != 0)
		{
			if (fadt[extendedOffset] != 1 || fadt[extendedOffset + 1] < 16 || fadt[extendedOffset + 2] != 0 ||
				fadt[extendedOffset + 3] is not (0 or 2))
				return false;

			address = Read64(fadt, extendedOffset + 4);
		}

		if (address > ushort.MaxValue - 1)
			return false;

		port = (ushort)address;
		return true;
	}
}
