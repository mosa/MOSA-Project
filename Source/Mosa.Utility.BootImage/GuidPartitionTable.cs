// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Hashing;
using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Misc;

namespace Mosa.Utility.BootImage;

public class GuidPartitionTable
{
	private const uint SectorSize = 512;
	private const uint HeaderSize = 92;
	private const uint PartitionEntrySize = 128;
	private const uint PartitionEntryCount = 128;
	private const uint PartitionEntryBlocks = PartitionEntrySize * PartitionEntryCount / SectorSize;
	private const uint PrimaryHeaderLba = 1;
	private const uint PrimaryEntriesLba = 2;

	public const uint PartitionStartLba = 2048;
	public const uint BackupBlockCount = PartitionEntryBlocks + 1;

	private readonly IDiskDevice diskDevice;

	public ulong PartitionBlockCount => diskDevice.TotalBlocks - BackupBlockCount - PartitionStartLba;

	public GuidPartitionTable(IDiskDevice diskDevice)
	{
		ArgumentNullException.ThrowIfNull(diskDevice);
		if (diskDevice.BlockSize != SectorSize)
			throw new ArgumentException("GPT image generation requires 512-byte sectors.", nameof(diskDevice));
		if (diskDevice.TotalBlocks <= PartitionStartLba + PartitionEntryBlocks + 1)
			throw new ArgumentException("The disk is too small for the EFI system partition and backup GPT.", nameof(diskDevice));
		if (!diskDevice.CanWrite)
			throw new ArgumentException("The disk must be writable.", nameof(diskDevice));

		this.diskDevice = diskDevice;
	}

	public void Write()
	{
		var backupHeaderLba = diskDevice.TotalBlocks - 1;
		var backupEntriesLba = backupHeaderLba - PartitionEntryBlocks;
		var lastUsableLba = backupEntriesLba - 1;
		var diskGuid = Guid.NewGuid();

		var entries = new DataBlock(PartitionEntryCount * PartitionEntrySize);
		entries.SetBytes(0, Guid.Parse("C12A7328-F81F-11D2-BA4B-00A0C93EC93B").ToByteArray());
		entries.SetBytes(16, Guid.NewGuid().ToByteArray());
		entries.SetULong(32, PartitionStartLba);
		entries.SetULong(40, lastUsableLba);
		entries.SetBytes(56, Encoding.Unicode.GetBytes("MOSA EFI System"));

		var entriesCrc = Crc32.HashToUInt32(entries.Data);
		var primary = CreateHeader(PrimaryHeaderLba, backupHeaderLba, PrimaryEntriesLba, lastUsableLba, diskGuid, entriesCrc);
		var backup = CreateHeader(backupHeaderLba, PrimaryHeaderLba, backupEntriesLba, lastUsableLba, diskGuid, entriesCrc);

		WriteBlocks(PrimaryEntriesLba, PartitionEntryBlocks, entries.Data);
		WriteBlocks(PrimaryHeaderLba, 1, primary);
		WriteBlocks(backupEntriesLba, PartitionEntryBlocks, entries.Data);
		WriteBlocks(backupHeaderLba, 1, backup);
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

	private void WriteBlocks(ulong block, uint count, byte[] data)
	{
		if (!diskDevice.WriteBlock(block, count, data))
			throw new IOException($"Unable to write GPT blocks at LBA {block}.");
	}
}
