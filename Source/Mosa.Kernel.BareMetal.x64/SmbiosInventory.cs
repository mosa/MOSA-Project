// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Kernel.BareMetal.x64;

internal sealed class SmbiosInventory
{
	internal string BiosVendor { get; private set; } = "unavailable";
	internal string BiosVersion { get; private set; } = "unavailable";
	internal string BiosDate { get; private set; } = "unavailable";
	internal string Manufacturer { get; private set; } = "unavailable";
	internal string Product { get; private set; } = "unavailable";
	internal string Version { get; private set; } = "unavailable";

	internal static bool TryGetTableRange(byte[] entry, out uint address, out uint length)
	{
		address = length = 0;
		if (entry.Length < 31 || entry[0] != '_' || entry[1] != 'S' || entry[2] != 'M' || entry[3] != '_' ||
			entry[5] < 31 || entry[5] > entry.Length || entry[16] != '_' || entry[17] != 'D' || entry[18] != 'M' || entry[19] != 'I' || entry[20] != '_')
			return false;

		var sum = 0;
		for (var index = 0; index < entry[5]; index++)
			sum += entry[index];
		var intermediateSum = 0;
		for (var index = 16; index < 31; index++)
			intermediateSum += entry[index];
		if ((sum & 255) != 0 || (intermediateSum & 255) != 0)
			return false;

		length = (uint)(entry[22] | entry[23] << 8);
		address = (uint)entry[24] | (uint)entry[25] << 8 | (uint)entry[26] << 16 | (uint)entry[27] << 24;
		return address != 0 && length != 0 && (ulong)address + length <= 0x100000000UL;
	}

	internal static bool TryParse(byte[] table, out SmbiosInventory inventory)
	{
		inventory = new SmbiosInventory();
		var found = false;
		for (var offset = 0; offset < table.Length;)
		{
			if (table.Length - offset < 4)
				return false;
			var length = table[offset + 1];
			if (length < 4 || length > table.Length - offset)
				return false;

			var strings = offset + length;
			var end = strings;
			while (end + 1 < table.Length && (table[end] != 0 || table[end + 1] != 0))
				end++;
			if (end + 1 >= table.Length)
				return false;

			if (table[offset] == 0)
			{
				if (length < 9)
					return false;
				inventory.BiosVendor = ReadString(table, strings, end, table[offset + 4]);
				inventory.BiosVersion = ReadString(table, strings, end, table[offset + 5]);
				inventory.BiosDate = ReadString(table, strings, end, table[offset + 8]);
				found = true;
			}
			else if (table[offset] == 1)
			{
				if (length < 8)
					return false;
				inventory.Manufacturer = ReadString(table, strings, end, table[offset + 4]);
				inventory.Product = ReadString(table, strings, end, table[offset + 5]);
				inventory.Version = ReadString(table, strings, end, table[offset + 6]);
			}
			if (table[offset] == 127)
				return found;
			offset = end + 2;
		}
		return found;
	}

	private static string ReadString(byte[] table, int start, int end, byte index)
	{
		if (index == 0)
			return "unavailable";
		for (var current = 1; start < end; current++)
		{
			var stop = start;
			while (stop < end && table[stop] != 0)
				stop++;
			if (current == index)
			{
				var text = new StringBuilder();
				for (var position = start; position < stop; position++)
					text.Append(table[position] is >= 32 and <= 126 ? (char)table[position] : '?');
				return text.ToString();
			}
			start = stop + 1;
		}
		return "unavailable";
	}
}
