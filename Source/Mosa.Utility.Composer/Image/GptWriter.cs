// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Hashing;
using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Misc;

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// Writes a single-partition GUID partition table (plus its protective
/// MBR) to a disk device: the partition type comes from the layout (a
/// friendly name or a raw GUID), and bootable sets the legacy-boot
/// attribute — on GPT there is no boot partition as such (§8.2).
/// </summary>
internal static class GptWriter
{
	private const uint SectorSize = 512;
	private const uint HeaderSize = 92;
	private const uint PartitionEntrySize = 128;
	private const uint PartitionEntryCount = 128;
	private const uint PartitionEntryBlocks = PartitionEntrySize * PartitionEntryCount / SectorSize;
	private const uint PrimaryHeaderLba = 1;
	private const uint PrimaryEntriesLba = 2;
	private const ulong LegacyBootAttribute = 1UL << 2;

	private static readonly Guid EfiSystemPartition = Guid.Parse("C12A7328-F81F-11D2-BA4B-00A0C93EC93B");

	public static void Write(IDiskDevice disk, PartitionLayout partition, byte[] bootCode)
	{
		// Protective MBR.
		var mbr = new MasterBootBlock(disk)
		{
			DiskSignature = 0x12345678,
			Code = bootCode
		};

		mbr.Partitions[0].Bootable = false;
		mbr.Partitions[0].StartLBA = 1;
		mbr.Partitions[0].TotalBlocks = disk.TotalBlocks - 1;
		mbr.Partitions[0].PartitionType = PartitionType.GPT;
		mbr.Write();

		var backupHeaderLba = disk.TotalBlocks - 1;
		var backupEntriesLba = backupHeaderLba - PartitionEntryBlocks;
		var lastUsableLba = backupEntriesLba - 1;
		var diskGuid = Guid.NewGuid();

		var firstLba = (ulong)(partition.Offset / SectorSize);
		var lastLba = firstLba + (ulong)(partition.Size / SectorSize) - 1;

		if (lastLba > lastUsableLba)
			throw new InvalidOperationException($"The partition ends at LBA {lastLba}, past the GPT's last usable LBA {lastUsableLba}.");

		var entries = new DataBlock(PartitionEntryCount * PartitionEntrySize);
		entries.SetBytes(0, TypeGuid(partition.Type).ToByteArray());
		entries.SetBytes(16, Guid.NewGuid().ToByteArray());
		entries.SetULong(32, firstLba);
		entries.SetULong(40, lastLba);
		entries.SetULong(48, partition.Bootable ? LegacyBootAttribute : 0);
		var partitionName = partition.Name ?? string.Empty;
		entries.SetBytes(56, Encoding.Unicode.GetBytes(partitionName.Length <= 36 ? partitionName : partitionName[..36]));

		var entriesCrc = Crc32.HashToUInt32(entries.Data);
		var primary = CreateHeader(PrimaryHeaderLba, backupHeaderLba, PrimaryEntriesLba, lastUsableLba, diskGuid, entriesCrc);
		var backup = CreateHeader(backupHeaderLba, PrimaryHeaderLba, backupEntriesLba, lastUsableLba, diskGuid, entriesCrc);

		WriteBlocks(disk, PrimaryEntriesLba, PartitionEntryBlocks, entries.Data);
		WriteBlocks(disk, PrimaryHeaderLba, 1, primary);
		WriteBlocks(disk, backupEntriesLba, PartitionEntryBlocks, entries.Data);
		WriteBlocks(disk, backupHeaderLba, 1, backup);
	}

	private static Guid TypeGuid(string type)
	{
		if (string.IsNullOrEmpty(type) || type.Equals("fat", StringComparison.OrdinalIgnoreCase))
			return EfiSystemPartition;

		if (Guid.TryParse(type, out var guid))
			return guid;

		throw new FormatException($"The partition type '{type}' is not a friendly name or a GPT GUID. A raw hex type byte applies to MBR disks only.");
	}

	private static byte[] CreateHeader(ulong currentLba, ulong backupLba, ulong entriesLba, ulong lastUsableLba, Guid diskGuid, uint entriesCrc)
	{
		var header = new DataBlock(SectorSize);
		header.SetBytes(0, Encoding.ASCII.GetBytes("EFI PART"));
		header.SetUInt32(8, 0x00010000);
		header.SetUInt32(12, HeaderSize);
		header.SetULong(24, currentLba);
		header.SetULong(32, backupLba);
		header.SetULong(40, PrimaryEntriesLba + PartitionEntryBlocks);
		header.SetULong(48, lastUsableLba);
		header.SetBytes(56, diskGuid.ToByteArray());
		header.SetULong(72, entriesLba);
		header.SetUInt32(80, PartitionEntryCount);
		header.SetUInt32(84, PartitionEntrySize);
		header.SetUInt32(88, entriesCrc);
		header.SetUInt32(16, Crc32.HashToUInt32(header.Data.AsSpan(0, (int)HeaderSize)));
		return header.Data;
	}

	private static void WriteBlocks(IDiskDevice disk, ulong block, uint count, byte[] data)
	{
		if (!disk.WriteBlock(block, count, data))
			throw new IOException($"Unable to write GPT blocks at LBA {block}.");
	}
}
