// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using Mosa.DeviceSystem.Misc;

namespace Mosa.DeviceSystem.Disks;

/// <summary>Discovers primary MBR partitions or partitions in a validated primary GPT.</summary>
public static class PartitionTable
{
	// Bound both memory use and the number of devices created from untrusted disk data.
	private const uint MaxEntries = 4096;
	private const ulong MaxEntryBytes = 4 * 1024 * 1024;

	public static GenericPartition[] Read(IDiskDevice disk)
	{
		var mbr = new MasterBootBlock(disk);
		if (!mbr.Valid)
			return new GenericPartition[0];

		foreach (var entry in mbr.Partitions)
			if (entry.PartitionType == PartitionType.GPT)
				return ReadGpt(disk);

		var partitions = new List<GenericPartition>();
		foreach (var entry in mbr.Partitions)
		{
			if (entry.PartitionType == PartitionType.Empty || entry.PartitionType == PartitionType.ExtendedPartition || entry.PartitionType == PartitionType.OldExtendedPartition || entry.TotalBlocks == 0 || entry.StartLBA == 0 || entry.StartLBA >= disk.TotalBlocks || entry.TotalBlocks > disk.TotalBlocks - entry.StartLBA)
				continue;
			partitions.Add(entry);
		}
		return partitions.ToArray();
	}

	private static GenericPartition[] ReadGpt(IDiskDevice disk)
	{
		var empty = new GenericPartition[0];
		if (disk.BlockSize != 512 || disk.TotalBlocks < 3)
			return empty;
		var bytes = new byte[512];
		if (!disk.ReadBlock(1, 1, bytes))
			return empty;
		var header = new DataBlock(bytes);
		if (header.GetString(0, 8) != "EFI PART" || header.GetUInt32(8) != 0x00010000 || header.GetUInt32(20) != 0)
			return empty;
		var headerSize = header.GetUInt32(12);
		if (headerSize < 92 || headerSize > 512)
			return empty;
		var headerCrc = header.GetUInt32(16);
		header.SetUInt32(16, 0);
		if (Crc32(bytes, headerSize) != headerCrc)
			return empty;

		var first = header.GetULong(40);
		var last = header.GetULong(48);
		var entriesLba = header.GetULong(72);
		var count = header.GetUInt32(80);
		var size = header.GetUInt32(84);
		var entryBytes = (ulong)count * size;
		if (header.GetULong(24) != 1 || header.GetULong(32) != disk.TotalBlocks - 1 || first < 2 || first > last || last >= disk.TotalBlocks - 1 || count == 0 || count > MaxEntries || size < 128 || size % 128 != 0 || (size / 128 & (size / 128 - 1)) != 0 || entryBytes > MaxEntryBytes)
			return empty;
		var sectors = (entryBytes + 511) / 512;
		if (entriesLba < 2 || entriesLba >= first || sectors > first - entriesLba || sectors > disk.TotalBlocks - 2 - last)
			return empty;

		var entries = new byte[(int)(sectors * 512)];
		var sector = new byte[512];
		for (uint block = 0; block < sectors; block++)
		{
			if (!disk.ReadBlock(entriesLba + block, 1, sector))
				return empty;
			for (uint i = 0; i < 512; i++)
				entries[block * 512 + i] = sector[i];
		}
		if (Crc32(entries, (uint)entryBytes) != header.GetUInt32(88))
			return empty;
		var data = new DataBlock(entries);
		var partitions = new List<GenericPartition>();
		for (uint index = 0; index < count; index++)
		{
			var offset = index * size;
			var used = false;
			for (uint i = 0; i < 16; i++)
				used |= entries[offset + i] != 0;
			if (!used)
				continue;
			var start = data.GetULong(offset + 32);
			var end = data.GetULong(offset + 40);
			if (start < first || start > end || end > last)
				return empty;
			foreach (var existing in partitions)
				if (start < existing.EndLBA && existing.StartLBA <= end)
					return empty;
			partitions.Add(new GenericPartition(index) { StartLBA = start, TotalBlocks = end - start + 1, ReadOnly = (data.GetULong(offset + 48) & (1UL << 60)) != 0 });
		}
		return partitions.ToArray();
	}

	private static uint Crc32(byte[] data, uint length)
	{
		var crc = uint.MaxValue;
		for (uint i = 0; i < length; i++)
		{
			crc ^= data[i];
			for (var bit = 0; bit < 8; bit++)
				crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320U : 0U);
		}
		return ~crc;
	}
}
