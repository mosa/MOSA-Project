// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Mosa.Utility.Composer.Image;
using FrameworkDevice = Mosa.DeviceSystem.Framework.Device;

namespace Mosa.Utility.Composer.xUnit;

/// <summary>
/// One entry of a scanned directory: the long name its VFAT entries
/// resolve to (null when the entry has none), and the raw 11-character
/// short name.
/// </summary>
internal sealed record ScannedEntry(string LongName, string ShortName, bool IsDirectory, uint FirstCluster, uint Size, FatFileAttributes Attributes);

/// <summary>
/// The result of scanning one directory of a built image: its entries,
/// and how many raw long-file-name entries the directory holds.
/// </summary>
internal sealed record ScannedDirectory(List<ScannedEntry> Entries, int LongNameEntryCount);

/// <summary>
/// An LFN-aware scan of a built image's directories, for the tests:
/// FatFileSystem's own browsing skips long-file-name entries, so this
/// walks the raw directory entries, assembles each long name from the
/// entries in front of its short entry, and verifies the sequence
/// numbers and the checksum against the short name — a malformed
/// long name fails the scan.
/// </summary>
internal static class ImageLongNameScan
{
	private static readonly int[] CharacterOffsets = [1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30];

	public static ScannedDirectory Scan(Stream image, params string[] directoryPath)
	{
		image.Seek(0, SeekOrigin.Begin);
		var totalBlocks = (ulong)(image.Length / 512);
		var driver = new StreamDiskDriver(image, totalBlocks);
		var diskDevice = new FrameworkDevice { DeviceDriver = driver };
		driver.Setup(diskDevice);
		driver.Initialize();
		driver.Start();

		try
		{
			ulong startLba;
			ulong blocks;

			var header = driver.ReadBlock(1, 1);
			if (Encoding.ASCII.GetString(header, 0, 8) == "EFI PART")
			{
				var entries = driver.ReadBlock(2, 1);
				startLba = BinaryPrimitives.ReadUInt64LittleEndian(entries.AsSpan(32, 8));
				var lastLba = BinaryPrimitives.ReadUInt64LittleEndian(entries.AsSpan(40, 8));
				blocks = lastLba - startLba + 1;
			}
			else
			{
				var mbr = new MasterBootBlock(driver);
				if (mbr.Partitions[0].TotalBlocks == 0)
					throw new InvalidDataException("The MBR has no first partition.");

				startLba = mbr.Partitions[0].StartLBA;
				blocks = mbr.Partitions[0].TotalBlocks;
			}

			var partitionDriver = new PartitionDeviceDriver();
			var device = new FrameworkDevice
			{
				Configuration = new DiskPartitionConfiguration
				{
					Index = 0,
					ReadOnly = true,
					StartLBA = startLba,
					TotalBlocks = blocks
				},
				DeviceDriver = partitionDriver,
				Parent = diskDevice
			};

			partitionDriver.Setup(device);
			partitionDriver.Initialize();
			partitionDriver.Start();

			var fat = new FatFileSystem(partitionDriver);
			var bootSector = partitionDriver.ReadBlock(0, 1);
			var cluster = BinaryPrimitives.ReadUInt32LittleEndian(bootSector.AsSpan(44, 4)); // FAT32 root cluster

			var scanned = ScanDirectory(fat, cluster);
			foreach (var segment in directoryPath)
			{
				var next = Find(scanned, segment)
					?? throw new DirectoryNotFoundException($"'{segment}' is not in the scanned directory.");
				if (!next.IsDirectory)
					throw new DirectoryNotFoundException($"'{segment}' is not a directory.");

				scanned = ScanDirectory(fat, next.FirstCluster);
			}

			return scanned;
		}
		finally
		{
			driver.Dispose();
		}
	}

	private static ScannedEntry Find(ScannedDirectory directory, string name)
	{
		foreach (var entry in directory.Entries)
		{
			if (string.Equals(entry.LongName, name, StringComparison.OrdinalIgnoreCase))
				return entry;

			var baseName = entry.ShortName[..8].TrimEnd();
			var extension = entry.ShortName[8..].TrimEnd();
			var dotted = extension.Length == 0 ? baseName : baseName + "." + extension;
			if (string.Equals(dotted, name, StringComparison.OrdinalIgnoreCase))
				return entry;
		}

		return null;
	}

	private static ScannedDirectory ScanDirectory(FatFileSystem fat, uint firstCluster)
	{
		var entries = new List<ScannedEntry>();
		var pending = new List<byte[]>();
		var longNameEntryCount = 0;
		var cluster = firstCluster;

		while (cluster >= 2 && cluster < 0x0FFFFFF8)
		{
			var data = fat.ReadCluster(cluster);

			for (var offset = 0; offset + 32 <= data.Length; offset += 32)
			{
				var first = data[offset];
				if (first == 0x00)
					return new ScannedDirectory(entries, longNameEntryCount);

				if (first == 0xE5)
				{
					pending.Clear();
					continue;
				}

				var attributes = data[offset + 11];
				if (attributes == 0x0F)
				{
					var entry = new byte[32];
					Array.Copy(data, offset, entry, 0, 32);
					pending.Add(entry);
					longNameEntryCount++;
					continue;
				}

				if ((attributes & 0x08) != 0)
				{
					pending.Clear();
					continue; // volume label
				}

				var shortName = Encoding.ASCII.GetString(data, offset, 11);
				string longName = null;
				if (pending.Count > 0)
				{
					longName = AssembleLongName(pending, data, offset);
					pending.Clear();
				}

				entries.Add(new ScannedEntry(
					longName,
					shortName,
					(attributes & 0x10) != 0,
					(uint)(data[offset + 26] | (data[offset + 27] << 8) | (data[offset + 20] << 16) | (data[offset + 21] << 24)),
					BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 28, 4)),
					(FatFileAttributes)attributes));
			}

			cluster = fat.GetNextCluster(cluster);
		}

		return new ScannedDirectory(entries, longNameEntryCount);
	}

	private static string AssembleLongName(List<byte[]> pending, byte[] shortEntryData, int shortEntryOffset)
	{
		byte checksum = 0;
		for (var index = 0; index < 11; index++)
		{
			var value = shortEntryData[shortEntryOffset + index];
			checksum = (byte)(((checksum & 1) << 7) + (checksum >> 1) + value);
		}

		var characters = new char[pending.Count * 13];
		for (var stored = 0; stored < pending.Count; stored++)
		{
			var entry = pending[stored];
			var sequence = entry[0] & 0x1F;
			if (sequence != pending.Count - stored || (entry[0] & 0x40) != (stored == 0 ? 0x40 : 0))
				throw new InvalidDataException("The long file name entries are out of sequence.");
			if (entry[11] != 0x0F || entry[12] != 0 || entry[13] != checksum)
				throw new InvalidDataException("A long file name entry does not match its short entry.");

			for (var index = 0; index < 13; index++)
				characters[(sequence - 1) * 13 + index] = (char)BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(CharacterOffsets[index], 2));
		}

		var length = 0;
		while (length < characters.Length && characters[length] != '\0')
			length++;

		return new string(characters, 0, length);
	}
}
