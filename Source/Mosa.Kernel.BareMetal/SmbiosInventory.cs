// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using System.Text;

namespace Mosa.Kernel.BareMetal;

internal sealed class SmbiosInventory
{
	internal string BiosVendor { get; private set; } = "unavailable";

	internal string BiosVersion { get; private set; } = "unavailable";

	internal string BiosDate { get; private set; } = "unavailable";

	internal string Manufacturer { get; private set; } = "unavailable";

	internal string Product { get; private set; } = "unavailable";

	internal string Version { get; private set; } = "unavailable";

	internal string SerialNumber { get; private set; } = "unavailable";

	internal string BoardManufacturer { get; private set; } = "unavailable";

	internal string BoardProduct { get; private set; } = "unavailable";

	internal string BoardVersion { get; private set; } = "unavailable";

	internal string BoardSerialNumber { get; private set; } = "unavailable";

	internal bool HasChassis { get; private set; }

	internal string ChassisManufacturer { get; private set; } = "unavailable";

	internal string ChassisVersion { get; private set; } = "unavailable";

	internal byte ChassisType { get; private set; }

	internal List<Processor> Processors { get; } = new();

	internal List<MemoryDevice> MemoryDevices { get; } = new();

	internal sealed class Processor
	{
		internal string Socket;
		internal string Manufacturer;
		internal string Model;
		internal string SerialNumber;
		internal uint Family;
		internal uint CoreCount;
		internal uint EnabledCoreCount;
		internal uint ThreadCount;
		internal uint MaximumMHz;
		internal uint CurrentMHz;
	}

	internal sealed class MemoryDevice
	{
		internal string Locator;
		internal string Manufacturer;
		internal string PartNumber;
		internal string SerialNumber;
		internal ulong SizeKiB;
		internal bool SizeKnown;
		internal uint Speed;
		internal byte Type;
		internal byte FormFactor;
	}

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

	internal static bool TryGetMultibootTableRange(uint tagDataSize, uint tableLength, out uint tableOffset)
	{
		const uint tableOffsetInTag = 8;
		const uint maximumTableSize = 1024 * 1024;
		tableOffset = tableOffsetInTag;
		return tagDataSize >= tableOffsetInTag && tableLength != 0 && tableLength <= maximumTableSize && tableLength <= tagDataSize - tableOffsetInTag;
	}

	internal static bool TryParse(byte[] table, out SmbiosInventory inventory, bool includeSerialNumbers = false)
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
				if (includeSerialNumbers)
					inventory.SerialNumber = ReadString(table, strings, end, table[offset + 7]);
			}
			else if (table[offset] == 2)
			{
				if (length < 7)
					return false;

				inventory.BoardManufacturer = ReadString(table, strings, end, table[offset + 4]);
				inventory.BoardProduct = ReadString(table, strings, end, table[offset + 5]);
				inventory.BoardVersion = ReadString(table, strings, end, table[offset + 6]);
				if (includeSerialNumbers && length > 7)
					inventory.BoardSerialNumber = ReadString(table, strings, end, table[offset + 7]);
			}
			else if (table[offset] == 3)
			{
				if (length < 7)
					return false;

				inventory.HasChassis = true;
				inventory.ChassisManufacturer = ReadString(table, strings, end, table[offset + 4]);
				inventory.ChassisType = (byte)(table[offset + 5] & 0x7F);
				inventory.ChassisVersion = ReadString(table, strings, end, table[offset + 6]);
			}
			else if (table[offset] == 4)
			{
				if (length < 26)
					return false;

				var family = table[offset + 6];
				inventory.Processors.Add(new Processor
				{
					Socket = ReadString(table, strings, end, table[offset + 4]),
					Manufacturer = ReadString(table, strings, end, table[offset + 7]),
					Model = ReadString(table, strings, end, table[offset + 16]),
					SerialNumber = includeSerialNumbers && length > 32 ? ReadString(table, strings, end, table[offset + 32]) : "unavailable",
					Family = family == 0xFE ? (length >= 42 ? Read16(table, offset + 40) : 0) : family,
					CoreCount = ReadProcessorCount(table, offset, length, 35, 42),
					EnabledCoreCount = ReadProcessorCount(table, offset, length, 36, 44),
					ThreadCount = ReadProcessorCount(table, offset, length, 37, 46),
					MaximumMHz = Read16(table, offset + 20),
					CurrentMHz = Read16(table, offset + 22)
				});
			}
			else if (table[offset] == 17)
			{
				if (length < 21)
					return false;

				var size = Read16(table, offset + 12);
				var memory = new MemoryDevice
				{
					Locator = ReadString(table, strings, end, table[offset + 16]),
					Manufacturer = length > 23 ? ReadString(table, strings, end, table[offset + 23]) : "unavailable",
					PartNumber = length > 26 ? ReadString(table, strings, end, table[offset + 26]) : "unavailable",
					SerialNumber = includeSerialNumbers && length > 24 ? ReadString(table, strings, end, table[offset + 24]) : "unavailable",
					SizeKnown = size != 0xFFFF,
					SizeKiB = (size & 0x8000) != 0 ? size & 0x7FFF : (ulong)size * 1024,
					Speed = length >= 23 ? Read16(table, offset + 21) : 0,
					Type = table[offset + 18],
					FormFactor = table[offset + 14]
				};

				if (size == 0x7FFF)
				{
					memory.SizeKnown = length >= 32;
					memory.SizeKiB = memory.SizeKnown ? ((uint)table[offset + 28] | (uint)table[offset + 29] << 8 |
						(uint)table[offset + 30] << 16 | (uint)(table[offset + 31] & 0x7F) << 24) * 1024UL : 0;
				}

				if (!memory.SizeKnown)
					memory.SizeKiB = 0;

				inventory.MemoryDevices.Add(memory);
			}

			if (table[offset] == 127)
				return found;

			offset = end + 2;
		}
		return found;
	}

	private static uint Read16(byte[] table, int offset) => (uint)(table[offset] | table[offset + 1] << 8);

	private static uint ReadProcessorCount(byte[] table, int offset, int length, int field, int extendedField)
	{
		if (length <= field)
			return 0;

		var value = table[offset + field];
		return value == 0xFF ? (length >= extendedField + 2 ? Read16(table, offset + extendedField) : 0) : value;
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
