// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;
using Mosa.Compiler.Common;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class Fat32ImageAcceptanceTests
{
	private const uint SectorSize = 512;
	private const uint MinimumFat32Sectors = 66600;
	private const string VolumeLabel = "MOSA FAT32X";
	private const string PayloadName = "PAYLOAD BIN";
	private static readonly byte[] SerialId = [0xA1, 0xB2, 0xC3, 0xD4];

	[Theory]
	[InlineData(ImageFirmware.Bios)]
	[InlineData(ImageFirmware.Uefi)]
	public void DefaultFat32ImagesHaveValidLayoutsAndReadBackPayload(ImageFirmware firmware)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-fat32-default-{Guid.NewGuid():N}.img");
		var payloadFiles = new[]
		{
			(FileName: "limine.cfg", ShortName: "LIMINE  CFG", Content: CreatePayload(4097, 11)),
			(FileName: "kernel.bin", ShortName: "KERNEL  BIN", Content: CreatePayload(7003, 31)),
			(FileName: "limine.sys", ShortName: "LIMINE  SYS", Content: CreatePayload(2049, 47)),
			(FileName: "EFI/BOOT/BOOTX64.EFI", ShortName: "BOOTX64 EFI", Content: CreatePayload(9001, 59))
		};
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				ImageFirmware = firmware,
				VolumeLabel = VolumeLabel,
				SerialID = SerialId
			};
			Assert.Equal(0u, options.BlockCount);
			Assert.Equal(Mosa.Utility.BootImage.FileSystem.FAT32, options.FileSystem);
			foreach (var payloadFile in payloadFiles)
				options.IncludeFiles.Add(new IncludeFile(payloadFile.FileName, payloadFile.Content));

			Generator.Create(options);

			using var image = File.OpenRead(path);
			Assert.Equal(0L, image.Length % SectorSize);
			Assert.Equal((long)Fat32ImageSizing.GetMinimumImageBlocks(options) * SectorSize, image.Length);
			var diskSectors = (ulong)(image.Length / SectorSize);
			var mbr = ReadSectors(image, 0, 1);
			Assert.Equal((ushort)0xAA55, Read16(mbr, 510));
			var partition = ReadFat32Partition(image, firmware, diskSectors, mbr);
			Assert.True(partition.SectorCount >= MinimumFat32Sectors);

			var boot = ReadSectors(image, partition.StartLba, 1);
			Assert.Equal((ushort)512, Read16(boot, 11));
			var sectorsPerCluster = boot[13];
			var reservedSectors = Read16(boot, 14);
			var fatCount = boot[16];
			var totalSectors = Read32(boot, 32);
			var sectorsPerFat = Read32(boot, 36);
			var rootEntries = Read16(boot, 17);
			Assert.NotEqual((byte)0, sectorsPerCluster);
			Assert.Equal((byte)2, fatCount);
			Assert.Equal(partition.SectorCount, (ulong)totalSectors);
			Assert.Equal(partition.StartLba, (ulong)Read32(boot, 28));
			Assert.Equal(SerialId, boot[67..71]);
			Assert.Equal(VolumeLabel, Encoding.ASCII.GetString(boot, 71, 11));

			// Independently derive the data-cluster count from the on-disk BPB fields.
			var rootDirectorySectors = ((ulong)rootEntries * 32 + SectorSize - 1) / SectorSize;
			var overhead = (ulong)reservedSectors + (ulong)fatCount * sectorsPerFat + rootDirectorySectors;
			Assert.True(totalSectors > overhead);
			var clusterCount = (totalSectors - overhead) / sectorsPerCluster;
			Assert.True(clusterCount >= 65525, $"FAT32 requires at least 65,525 data clusters, found {clusterCount}.");
			Assert.True((ulong)sectorsPerFat * SectorSize / 4 >= clusterCount + 2,
				"The FAT must have an entry for every data cluster and the reserved entries.");
			Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, totalSectors,
				out var geometrySectorsPerCluster, out var geometrySectorsPerFat, out var geometryClusterCount));
			Assert.Equal(sectorsPerCluster, geometrySectorsPerCluster);
			Assert.Equal(sectorsPerFat, geometrySectorsPerFat);
			Assert.Equal(clusterCount, geometryClusterCount);

			var fsInfoSector = Read16(boot, 48);
			var backupBootSector = Read16(boot, 50);
			Assert.Equal((ushort)1, fsInfoSector);
			Assert.Equal(boot, ReadSectors(image, partition.StartLba + backupBootSector, 1));
			var fsInfo = ReadSectors(image, partition.StartLba + fsInfoSector, 1);
			Assert.Equal(0x41615252U, Read32(fsInfo, 0));
			Assert.Equal(0x61417272U, Read32(fsInfo, 484));
			Assert.Equal(0xAA550000U, Read32(fsInfo, 508));
			Assert.Equal(fsInfo, ReadSectors(image, partition.StartLba + backupBootSector + 1, 1));

			var firstFatLba = partition.StartLba + reservedSectors;
			var firstFat = ReadSectors(image, firstFatLba, sectorsPerFat);
			var secondFat = ReadSectors(image, firstFatLba + sectorsPerFat, sectorsPerFat);
			Assert.Equal(firstFat, secondFat);
			var freeCount = Read32(fsInfo, 488);
			var nextFree = Read32(fsInfo, 492);
			if (freeCount != uint.MaxValue)
			{
				uint actualFree = 0;
				for (var cluster = 2u; cluster < clusterCount + 2; cluster++)
					if ((Read32(firstFat, checked((int)(cluster * 4))) & 0x0FFFFFFF) == 0)
						actualFree++;

				Assert.Equal(actualFree, freeCount);
			}

			if (nextFree != uint.MaxValue)
			{
				Assert.InRange((ulong)nextFree, 2UL, clusterCount + 1);
				Assert.Equal(0u, Read32(firstFat, checked((int)(nextFree * 4))) & 0x0FFFFFFF);
			}

			var firstDataLba = partition.StartLba + overhead;
			var rootCluster = Read32(boot, 44);
			Assert.Equal(2u, rootCluster);
			var rootLba = firstDataLba + (ulong)(rootCluster - 2) * sectorsPerCluster;
			var rootDirectory = ReadSectors(image, rootLba, sectorsPerCluster);
			var volumeEntry = FindEntry(rootDirectory, Encoding.ASCII.GetBytes(VolumeLabel));
			Assert.Equal((byte)0x08, volumeEntry[11]);
			Assert.Equal(boot[71..82], volumeEntry[..11]);
			foreach (var payloadFile in payloadFiles.Take(3))
				Assert.Equal(payloadFile.Content, ReadFilePayload(image, rootDirectory, payloadFile.ShortName,
					firstDataLba, firstFatLba, sectorsPerFat, sectorsPerCluster, clusterCount));

			if (firmware == ImageFirmware.Uefi)
			{
				var efiDirectoryEntry = FindEntry(rootDirectory, Encoding.ASCII.GetBytes("EFI        "));
				Assert.Equal((byte)0x10, (byte)(efiDirectoryEntry[11] & 0x10));
				var efiDirectory = ReadDirectoryCluster(image, firstDataLba, sectorsPerCluster, clusterCount, efiDirectoryEntry);
				var bootDirectoryEntry = FindEntry(efiDirectory, Encoding.ASCII.GetBytes("BOOT       "));
				Assert.Equal((byte)0x10, (byte)(bootDirectoryEntry[11] & 0x10));
				var bootDirectory = ReadDirectoryCluster(image, firstDataLba, sectorsPerCluster, clusterCount, bootDirectoryEntry);
				Assert.Equal(payloadFiles[3].Content, ReadFilePayload(image, bootDirectory, payloadFiles[3].ShortName,
					firstDataLba, firstFatLba, sectorsPerFat, sectorsPerCluster, clusterCount));
			}
			else
			{
				Assert.Equal(payloadFiles[3].Content, ReadFilePayload(image, rootDirectory, payloadFiles[3].ShortName,
					firstDataLba, firstFatLba, sectorsPerFat, sectorsPerCluster, clusterCount));
			}
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(ImageFirmware.Bios)]
	[InlineData(ImageFirmware.Uefi)]
	public void ExplicitMinimumFat32ImageSizeIsAccepted(ImageFirmware firmware)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-fat32-minimum-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				ImageFirmware = firmware
			};
			options.BlockCount = Fat32ImageSizing.GetMinimumImageBlocks(options);
			var expectedImageBlocks = options.BlockCount;
			Generator.Create(options);

			using var image = File.OpenRead(path);
			var diskSectors = (ulong)(image.Length / SectorSize);
			Assert.Equal((ulong)expectedImageBlocks, diskSectors);
			var mbr = ReadSectors(image, 0, 1);
			var partition = ReadFat32Partition(image, firmware, diskSectors, mbr);
			Assert.True(partition.SectorCount >= MinimumFat32Sectors);
			var boot = ReadSectors(image, partition.StartLba, 1);
			Assert.True(ComputeFat32ClusterCount(boot) >= 65525);
			Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, Read32(boot, 32),
				out var sectorsPerCluster, out _, out var clusterCount));
			Assert.Equal(boot[13], sectorsPerCluster);
			Assert.True(clusterCount >= 65525);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(ImageFirmware.Bios)]
	[InlineData(ImageFirmware.Uefi)]
	public void ExplicitlyUndersizedFat32PartitionIsRejected(ImageFirmware firmware)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-fat32-undersized-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				ImageFirmware = firmware
			};
			var minimumImageBlocks = Fat32ImageSizing.GetMinimumImageBlocks(options);
			var existingImage = Enumerable.Range(0, 1024).Select(value => (byte)(value * 13)).ToArray();
			File.WriteAllBytes(path, existingImage);
			options.BlockCount = minimumImageBlocks - 1;

			var error = Record.Exception(() => Generator.Create(options));
			Assert.IsType<ArgumentException>(error);
			Assert.Equal(existingImage, File.ReadAllBytes(path));
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static PartitionInfo ReadFat32Partition(Stream image, ImageFirmware firmware, ulong diskSectors, byte[] mbr)
	{
		if (firmware == ImageFirmware.Bios)
		{
			Assert.Equal(0x0B, mbr[446 + 4]);
			Assert.Equal((byte)0x80, mbr[446]);
			Assert.Equal(2048u, Read32(mbr, 446 + 8));
			return new PartitionInfo(Read32(mbr, 446 + 8), Read32(mbr, 446 + 12));
		}

		Assert.Equal(0xEE, mbr[446 + 4]);
		Assert.Equal((byte)0, mbr[446]);
		Assert.Equal(1u, Read32(mbr, 446 + 8));
		Assert.Equal(diskSectors - 1, (ulong)Read32(mbr, 446 + 12));
		var primaryHeader = ReadSectors(image, 1, 1);
		Assert.Equal("EFI PART", Encoding.ASCII.GetString(primaryHeader, 0, 8));
		var backupHeader = ReadSectors(image, diskSectors - 1, 1);
		Assert.Equal("EFI PART", Encoding.ASCII.GetString(backupHeader, 0, 8));
		Assert.Equal(diskSectors - 1, Read64(primaryHeader, 32));
		Assert.Equal(1UL, Read64(backupHeader, 32));

		var entryCount = Read32(primaryHeader, 80);
		var entrySize = Read32(primaryHeader, 84);
		Assert.Equal(128u, entryCount);
		Assert.Equal(128u, entrySize);
		var entrySectors = checked((uint)(((ulong)entryCount * entrySize + SectorSize - 1) / SectorSize));
		var primaryEntriesLba = Read64(primaryHeader, 72);
		var backupEntriesLba = Read64(backupHeader, 72);
		var primaryEntries = ReadSectors(image, primaryEntriesLba, entrySectors);
		var backupEntries = ReadSectors(image, backupEntriesLba, entrySectors);
		Assert.Equal(primaryEntries, backupEntries);
		Assert.Equal(Guid.Parse("C12A7328-F81F-11D2-BA4B-00A0C93EC93B"), new Guid(primaryEntries.AsSpan(0, 16)));
		var firstLba = Read64(primaryEntries, 32);
		var lastLba = Read64(primaryEntries, 40);
		Assert.True(lastLba >= firstLba);
		return new PartitionInfo(firstLba, lastLba - firstLba + 1);
	}

	private static uint ComputeFat32ClusterCount(byte[] boot)
	{
		var totalSectors = Read32(boot, 32);
		var reservedSectors = Read16(boot, 14);
		var fatCount = boot[16];
		var sectorsPerFat = Read32(boot, 36);
		var rootDirectorySectors = ((ulong)Read16(boot, 17) * 32 + SectorSize - 1) / SectorSize;
		var overhead = (ulong)reservedSectors + (ulong)fatCount * sectorsPerFat + rootDirectorySectors;
		Assert.True(totalSectors > overhead);
		return checked((uint)((totalSectors - overhead) / boot[13]));
	}

	private static byte[] ReadFilePayload(Stream image, byte[] directory, string shortName, ulong firstDataLba,
		ulong firstFatLba, uint sectorsPerFat, byte sectorsPerCluster, ulong clusterCount)
	{
		var entry = FindEntry(directory, Encoding.ASCII.GetBytes(shortName));
		var fileLength = checked((int)Read32(entry, 28));
		var firstCluster = ((uint)Read16(entry, 20) << 16) | Read16(entry, 26);
		return ReadFat32File(image, firstDataLba, firstFatLba, sectorsPerFat, sectorsPerCluster,
			clusterCount, firstCluster, fileLength);
	}

	private static byte[] ReadDirectoryCluster(Stream image, ulong firstDataLba, byte sectorsPerCluster,
		ulong clusterCount, byte[] directoryEntry)
	{
		var cluster = ((uint)Read16(directoryEntry, 20) << 16) | Read16(directoryEntry, 26);
		Assert.InRange(cluster, 2u, checked((uint)clusterCount + 1));
		var lba = firstDataLba + (ulong)(cluster - 2) * sectorsPerCluster;
		return ReadSectors(image, lba, sectorsPerCluster);
	}

	private static byte[] ReadFat32File(Stream image, ulong firstDataLba, ulong firstFatLba,
		uint sectorsPerFat, byte sectorsPerCluster, ulong clusterCount, uint cluster, int fileLength)
	{
		var result = new List<byte>(fileLength);
		var visited = new HashSet<uint>();
		var remaining = fileLength;
		while (remaining > 0)
		{
			Assert.InRange(cluster, 2u, checked((uint)clusterCount + 1));
			Assert.True(visited.Add(cluster), "The file's FAT32 cluster chain must not cycle.");
			var clusterLba = firstDataLba + (ulong)(cluster - 2) * sectorsPerCluster;
			var clusterBytes = ReadSectors(image, clusterLba, sectorsPerCluster);
			var take = Math.Min(remaining, clusterBytes.Length);
			result.AddRange(clusterBytes.AsSpan(0, take).ToArray());
			remaining -= take;

			var fatOffset = (ulong)cluster * 4;
			var fatSector = firstFatLba + fatOffset / SectorSize;
			Assert.True(fatSector < firstFatLba + sectorsPerFat);
			var fatBlock = ReadSectors(image, fatSector, 1);
			var nextCluster = Read32(fatBlock, (int)(fatOffset % SectorSize)) & 0x0FFFFFFF;
			if (remaining == 0)
				Assert.True(nextCluster >= 0x0FFFFFF8, $"Expected end-of-chain marker; found 0x{nextCluster:X8}.");
			else
				cluster = nextCluster;
		}
		return result.ToArray();
	}

	private static byte[] FindEntry(byte[] directory, byte[] expectedName)
	{
		for (var offset = 0; offset < directory.Length; offset += 32)
		{
			if (directory[offset] == 0)
				break;
			if (directory[offset] != 0xE5 && directory.AsSpan(offset, 11).SequenceEqual(expectedName))
				return directory.AsSpan(offset, 32).ToArray();
		}
		throw new Xunit.Sdk.XunitException($"Missing FAT directory entry '{Encoding.ASCII.GetString(expectedName)}'.");
	}

	private static byte[] CreatePayload(int length, int multiplier) =>
		Enumerable.Range(0, length).Select(index => (byte)(index * multiplier + 7)).ToArray();

	private static byte[] ReadSectors(Stream stream, ulong startLba, uint count)
	{
		var data = new byte[checked((int)((ulong)count * SectorSize))];
		stream.Position = checked((long)(startLba * SectorSize));
		stream.ReadExactly(data);
		return data;
	}

	private static ushort Read16(byte[] data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
	private static uint Read32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
	private static ulong Read64(byte[] data, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(offset));

	private readonly record struct PartitionInfo(ulong StartLba, ulong SectorCount);
}
