// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using Mosa.Compiler.Common;
using Mosa.DeviceSystem.Disks;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class GuidPartitionTableTests
{
	[Fact]
	public void WritesValidPrimaryAndBackupHeadersAndPartitionEntries()
	{
		var disk = new MemoryDisk(8192);
		var gpt = new GuidPartitionTable(disk);
		gpt.Write();

		var primary = disk.ReadBlock(1, 1);
		var backup = disk.ReadBlock(8191, 1);
		var primaryEntries = disk.ReadBlock(2, 32);
		var backupEntries = disk.ReadBlock(8159, 32);
		Assert.Equal(primaryEntries, backupEntries);
		Assert.Equal(Guid.Parse("C12A7328-F81F-11D2-BA4B-00A0C93EC93B"), new Guid(primaryEntries.AsSpan(0, 16)));
		Assert.NotEqual(Guid.Empty, new Guid(primaryEntries.AsSpan(16, 16)));
		Assert.Equal(2048UL, Read64(primaryEntries, 32));
		Assert.Equal(8158UL, Read64(primaryEntries, 40));
		Assert.Equal(6111UL, gpt.PartitionBlockCount);
		Assert.All(primaryEntries[128..], value => Assert.Equal(0, value));

		CheckHeader(primary, 1, 8191, 2, primaryEntries);
		CheckHeader(backup, 8191, 1, 8159, backupEntries);
		Assert.Equal(primary[56..72], backup[56..72]);
	}

	[Fact]
	public void WritesGptMetadataAtLbasAbove32Bits()
	{
		var totalBlocks = (1UL << 32) + 8192;
		var disk = new SparseMemoryDisk(totalBlocks);
		var gpt = new GuidPartitionTable(disk);

		gpt.Write();

		var backupLba = totalBlocks - 1;
		var backupHeader = disk.ReadBlock(backupLba, 1);
		Assert.Equal(backupLba, Read64(backupHeader, 24));
		Assert.Equal(backupLba - 33, Read64(backupHeader, 48));
		Assert.Equal(totalBlocks - 2081, gpt.PartitionBlockCount);
	}

	[Fact]
	public void RejectsDisksTooSmallForPartitionAndBackup()
	{
		Assert.Throws<ArgumentException>(() => new GuidPartitionTable(new MemoryDisk(2081)));
	}

	[Fact]
	public void ReportsWriteFailure()
	{
		var disk = new MemoryDisk(8192) { FailWrites = true };
		Assert.Throws<IOException>(() => new GuidPartitionTable(disk).Write());
	}

	[Fact]
	public void ConcurrentBlockFileAccessKeepsBlocksSeparate()
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-blocks-{Guid.NewGuid():N}.img");
		try
		{
			using var disk = new BlockFileStreamDriver(path);
			Parallel.For(0, 64, index =>
			{
				var data = Enumerable.Repeat((byte)(index + 1), 512).ToArray();
				Assert.True(disk.WriteBlock((uint)index, 1, data));
			});
			Parallel.For(0, 64, index =>
			{
				var data = disk.ReadBlock((uint)index, 1);
				Assert.All(data, value => Assert.Equal((byte)(index + 1), value));
			});
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void GeneratedUefiPartitionDoesNotOverlapBackupGpt()
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-gpt-{Guid.NewGuid():N}.img");
		try
		{
			Generator.Create(new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = 65536,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT16
			});

			using var file = File.OpenRead(path);
			var mbr = ReadSector(file, 0);
			var primary = ReadSector(file, 1);
			var entries = ReadSector(file, 2);
			var partition = ReadSector(file, 2048);
			var backup = ReadSector(file, 65535);
			Assert.Equal(0xee, mbr[450]);
			Assert.Equal(2048UL, Read64(entries, 32));
			Assert.Equal(65502UL, Read64(entries, 40));
			Assert.Equal(2048U, Read32(partition, 28));
			Assert.Equal(65502UL, Read64(primary, 48));
			Assert.Equal(65535UL, Read64(backup, 24));
			Assert.Equal(1UL, Read64(backup, 32));
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static byte[] ReadSector(Stream stream, long sector)
	{
		var buffer = new byte[512];
		stream.Position = sector * buffer.Length;
		stream.ReadExactly(buffer);
		return buffer;
	}

	[Fact]
	public void BootImageOptionsDefaultToFat32()
	{
		var options = new BootImageOptions();
		Assert.Equal(Mosa.Utility.BootImage.FileSystem.FAT32, options.FileSystem);
	}

	[Fact]
	public void BiosImageRejectsCollidingShortNames()
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-fat-collision-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions { DiskImageFileName = path, ImageFirmware = ImageFirmware.Bios };
			options.IncludeFiles.Add(new IncludeFile("ABCDEFGH1.TXT", [1]));
			options.IncludeFiles.Add(new IncludeFile("ABCDEFGH2.TXT", [2]));
			Assert.Throws<ArgumentException>(() => Generator.Create(options));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(ImageFirmware.Bios)]
	[InlineData(ImageFirmware.Uefi)]
	public void Fat32ImagesRejectExplicitSizesBelowMinimum(ImageFirmware firmware)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-fat32-minimum-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = 8192,
				ImageFirmware = firmware,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT32
			};

			var minimum = Fat32ImageSizing.GetMinimumImageBlocks(options);
			var error = Assert.Throws<ArgumentException>(() => Generator.Create(options));
			Assert.Contains($"Minimum: {minimum} sectors ({minimum / 2048} MiB)", error.Message);
			Assert.False(File.Exists(path));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void GeneratedUefiFat32HasValidBootAndFsInfoSectors()
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-gpt-fat32-{Guid.NewGuid():N}.img");
		try
		{
			Generator.Create(new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = 150000,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT32
			});

			using var file = File.OpenRead(path);
			var boot = ReadSector(file, 2048);
			var fsInfo = ReadSector(file, 2049);
			Assert.Equal(2048U, Read32(boot, 28));
			Assert.Equal(0xaa55, BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(510)));
			Assert.Equal(0x41615252U, Read32(fsInfo, 0));
			Assert.Equal(0x61417272U, Read32(fsInfo, 484));
			Assert.Equal(0xaa550000U, Read32(fsInfo, 508));
			Assert.Equal(boot, ReadSector(file, 2054));
			Assert.Equal(fsInfo, ReadSector(file, 2055));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(Mosa.Utility.BootImage.FileSystem.FAT16, 65536)]
	[InlineData(Mosa.Utility.BootImage.FileSystem.FAT32, 150000)]
	public void GeneratedFatMirrorsRemainEqualAfterFileAllocation(Mosa.Utility.BootImage.FileSystem fileSystem, uint blocks)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-gpt-fat-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = blocks,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = fileSystem
			};
			options.IncludeFiles.Add(new IncludeFile("TEST.BIN", new byte[7000]));
			Generator.Create(options);

			using var file = File.OpenRead(path);
			var boot = ReadSector(file, 2048);
			var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
			var sectorsPerFat = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22));
			if (sectorsPerFat == 0)
				sectorsPerFat = checked((ushort)Read32(boot, 36));
			Assert.Equal(2, boot[16]);
			var firstFat = ReadSector(file, 2048 + reserved);
			Assert.NotEqual(0U, fileSystem == Mosa.Utility.BootImage.FileSystem.FAT16
				? BinaryPrimitives.ReadUInt16LittleEndian(firstFat.AsSpan(4))
				: Read32(firstFat, 12));
			for (var sector = 0; sector < sectorsPerFat; sector++)
			{
				Assert.Equal(ReadSector(file, 2048 + reserved + sector), ReadSector(file, 2048 + reserved + sectorsPerFat + sector));
			}
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(7000)]
	[InlineData(2 * 1024 * 1024 + 37)]
	public void GeneratedImagePreservesPresizedRootFile(int length)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-root-file-{Guid.NewGuid():N}.img");
		var payload = Enumerable.Range(0, length).Select(index => (byte)(index * 37)).ToArray();
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = 65536,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT16
			};
			options.IncludeFiles.Add(new IncludeFile("KERNEL.BIN", payload));
			Generator.Create(options);
			using var file = File.OpenRead(path);
			var boot = ReadSector(file, 2048);
			var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
			var fatSize = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22));
			var rootEntries = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(17));
			var rootSector = 2048 + reserved + boot[16] * fatSize;
			var dataSector = rootSector + (rootEntries * 32 + 511) / 512;
			var root = ReadSector(file, rootSector);
			var cluster = FindEntryCluster(root, "KERNEL  BIN", false);
			var entryOffsetInRoot = Enumerable.Range(0, root.Length / 32)
				.Select(index => index * 32)
				.Single(offset => System.Text.Encoding.ASCII.GetString(root, offset, 11) == "KERNEL  BIN");
			Assert.Equal((uint)length, Read32(root, entryOffsetInRoot + 28));
			var data = new List<byte>();
			var visited = new HashSet<uint>();
			while (data.Count < payload.Length)
			{
				Assert.True(visited.Add(cluster), "Cluster chain must not cycle.");
				for (var sector = 0; sector < boot[13]; sector++)
					data.AddRange(ReadSector(file, dataSector + (cluster - 2) * boot[13] + sector));
				var entryOffset = cluster * 2;
				var fatSector = ReadSector(file, 2048 + reserved + entryOffset / 512);
				cluster = BinaryPrimitives.ReadUInt16LittleEndian(fatSector.AsSpan((int)(entryOffset % 512)));
				if (data.Count < payload.Length)
					Assert.InRange(cluster, 2u, 0xffefu);
			}
			Assert.InRange(cluster, 0xfff8u, 0xffffu);
			Assert.Equal(payload, data.Take(payload.Length).ToArray());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(Mosa.Utility.BootImage.FileSystem.FAT16, 65536)]
	[InlineData(Mosa.Utility.BootImage.FileSystem.FAT32, 150000)]
	public void GeneratedImageContainsEfiFallbackFile(Mosa.Utility.BootImage.FileSystem fileSystem, uint blocks)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-esp-{Guid.NewGuid():N}.img");
		var payload = Enumerable.Range(0, 7000).Select(index => (byte)(index * 37)).ToArray();
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = blocks,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = fileSystem
			};
			options.IncludeFiles.Add(new IncludeFile("EFI/BOOT/BOOTX64.EFI", payload));
			options.IncludeFiles.Add(new IncludeFile("EFI/BOOT/OTHER.TXT", [42]));
			Generator.Create(options);

			using var file = File.OpenRead(path);
			var boot = ReadSector(file, 2048);
			var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
			var fatSize = (uint)BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22));
			if (fatSize == 0)
				fatSize = Read32(boot, 36);
			var rootEntries = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(17));
			var rootSector = 2048 + reserved + boot[16] * fatSize;
			var dataSector = rootSector + (rootEntries * 32 + 511) / 512;
			var root = fileSystem == Mosa.Utility.BootImage.FileSystem.FAT32 ? ReadSector(file, dataSector) : ReadSector(file, rootSector);
			var efiCluster = FindEntryCluster(root, "EFI        ", true);
			var efi = ReadSector(file, dataSector + (efiCluster - 2) * boot[13]);
			Assert.Equal(efiCluster, FindEntryCluster(efi, ".          ", true));
			Assert.Equal(0U, FindEntryCluster(efi, "..         ", true));
			var bootCluster = FindEntryCluster(efi, "BOOT       ", true);
			var bootDirectory = ReadSector(file, dataSector + (bootCluster - 2) * boot[13]);
			Assert.Equal(efiCluster, FindEntryCluster(bootDirectory, "..         ", true));
			var fileCluster = FindEntryCluster(bootDirectory, "BOOTX64 EFI", false);
			FindEntryCluster(bootDirectory, "OTHER   TXT", false);
			var data = new List<byte>();
			var fatStart = 2048 + reserved;
			while (data.Count < payload.Length)
			{
				for (var sector = 0; sector < boot[13]; sector++)
					data.AddRange(ReadSector(file, dataSector + (fileCluster - 2) * boot[13] + sector));
				if (data.Count >= payload.Length)
					break;
				var entryOffset = fileCluster * (fileSystem == Mosa.Utility.BootImage.FileSystem.FAT32 ? 4u : 2u);
				var fatSector = ReadSector(file, fatStart + entryOffset / 512);
				fileCluster = fileSystem == Mosa.Utility.BootImage.FileSystem.FAT32
					? Read32(fatSector, (int)(entryOffset % 512)) & 0x0fffffff
					: BinaryPrimitives.ReadUInt16LittleEndian(fatSector.AsSpan((int)(entryOffset % 512)));
				Assert.InRange(fileCluster, 2U, blocks);
			}
			Assert.Equal(payload, data.Take(payload.Length));
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static uint FindEntryCluster(byte[] directory, string name, bool isDirectory)
	{
		for (var offset = 0; offset < directory.Length; offset += 32)
		{
			if (System.Text.Encoding.ASCII.GetString(directory, offset, 11) != name)
				continue;
			Assert.Equal(isDirectory, (directory[offset + 11] & 0x10) != 0);
			return (uint)(BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(offset + 26))
				| (BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(offset + 20)) << 16));
		}
		var names = new List<string>();
		for (var offset = 0; offset < directory.Length; offset += 32)
		{
			if (directory[offset] == 0x00)
				break;
			if (directory[offset] == 0xe5)
				continue;
			names.Add(System.Text.Encoding.ASCII.GetString(directory, offset, 11));
		}
		throw new Xunit.Sdk.XunitException($"Missing FAT entry: {name}; found: {string.Join(", ", names)}");
	}

	[Theory]
	[InlineData("EFI//BOOT.EFI")]
	[InlineData("../BOOT.EFI")]
	[InlineData("EFI/LONGFILENAME.EFI")]
	[InlineData("EFI/BOOT.EFII")]
	[InlineData("EFI/BOOT?.EFI")]
	public void RejectsInvalidUefiPaths(string name)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-esp-path-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = 8192,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT12
			};
			options.IncludeFiles.Add(new IncludeFile(name, [42]));
			Assert.Throws<ArgumentException>(() => Generator.Create(options));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("EFI/BOOT.EFI", "efi/boot.efi")]
	[InlineData("EFI", "EFI/BOOT.EFI")]
	[InlineData("EFI/BOOT.EFI", "efi")]
	public void RejectsConflictingUefiPaths(string first, string second)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-esp-conflict-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = 8192,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT12
			};
			options.IncludeFiles.Add(new IncludeFile(first, [42]));
			options.IncludeFiles.Add(new IncludeFile(second, [43]));
			Assert.Throws<ArgumentException>(() => Generator.Create(options));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void RejectsImageWhenFileCannotFit()
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-esp-full-{Guid.NewGuid():N}.img");
		try
		{
			var options = new BootImageOptions
			{
				DiskImageFileName = path,
				BlockCount = 8192,
				ImageFirmware = ImageFirmware.Uefi,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT12
			};
			options.IncludeFiles.Add(new IncludeFile("BIG.BIN", new byte[4 * 1024 * 1024]));
			Assert.Throws<InvalidOperationException>(() => Generator.Create(options));
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static void CheckHeader(byte[] header, ulong current, ulong backup, ulong entriesLba, byte[] entries)
	{
		Assert.Equal("EFI PART", System.Text.Encoding.ASCII.GetString(header, 0, 8));
		Assert.Equal(0x00010000U, Read32(header, 8));
		Assert.Equal(92U, Read32(header, 12));
		Assert.Equal(current, Read64(header, 24));
		Assert.Equal(backup, Read64(header, 32));
		Assert.Equal(34UL, Read64(header, 40));
		Assert.Equal(8158UL, Read64(header, 48));
		Assert.Equal(entriesLba, Read64(header, 72));
		Assert.Equal(128U, Read32(header, 80));
		Assert.Equal(128U, Read32(header, 84));
		Assert.Equal(Crc32(entries), Read32(header, 88));
		var expectedCrc = Read32(header, 16);
		Array.Clear(header, 16, 4);
		Assert.Equal(Crc32(header.AsSpan(0, 92)), expectedCrc);
	}

	private static uint Read32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));

	private static ulong Read64(byte[] data, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(offset));

	private static uint Crc32(ReadOnlySpan<byte> data)
	{
		var crc = uint.MaxValue;
		foreach (var value in data)
		{
			crc ^= value;
			for (var bit = 0; bit < 8; bit++)
				crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320U : 0U);
		}
		return ~crc;
	}

	private sealed class SparseMemoryDisk(ulong totalBlocks) : IDiskDevice
	{
		private readonly Dictionary<ulong, byte[]> blocks = new();

		public bool CanWrite => true;

		public ulong TotalBlocks { get; } = totalBlocks;

		public uint BlockSize => 512;

		public byte[] ReadBlock(ulong block, uint count)
		{
			var buffer = new byte[checked((int)((ulong)count * BlockSize))];
			if (!ReadBlock(block, count, buffer))
				throw new IOException("Read failed.");
			return buffer;
		}

		public bool ReadBlock(ulong block, uint count, byte[] buffer)
		{
			var length = (ulong)count * BlockSize;
			if (block > TotalBlocks || count > TotalBlocks - block || buffer == null || length > (ulong)buffer.Length)
				return false;

			for (var index = 0U; index < count; index++)
				if (blocks.TryGetValue(block + index, out var sector))
					Array.Copy(sector, 0, buffer, checked((int)(index * BlockSize)), (int)BlockSize);

			return true;
		}

		public bool WriteBlock(ulong block, uint count, byte[] buffer)
		{
			var length = (ulong)count * BlockSize;
			if (block > TotalBlocks || count > TotalBlocks - block || buffer == null || length > (ulong)buffer.Length)
				return false;

			for (var index = 0U; index < count; index++)
			{
				var sector = new byte[BlockSize];
				Array.Copy(buffer, checked((int)(index * BlockSize)), sector, 0, (int)BlockSize);
				blocks[block + index] = sector;
			}

			return true;
		}
	}

	private sealed class MemoryDisk : IDiskDevice
	{
		private readonly byte[] data;

		public MemoryDisk(uint totalBlocks)
		{
			TotalBlocks = totalBlocks;
			data = new byte[checked((int)((ulong)totalBlocks * BlockSize))];
		}

		public bool CanWrite => true;

		public bool FailWrites { get; set; }

		public ulong TotalBlocks { get; }

		public uint BlockSize => 512;

		public byte[] ReadBlock(ulong block, uint count)
		{
			var buffer = new byte[checked((int)((ulong)count * BlockSize))];
			if (!ReadBlock(block, count, buffer))
				throw new IOException("Read failed.");
			return buffer;
		}

		public bool ReadBlock(ulong block, uint count, byte[] buffer)
		{
			if (block > TotalBlocks || count > TotalBlocks - block || buffer == null)
				return false;

			var length = checked((int)((ulong)count * BlockSize));
			if (buffer.Length < length)
				return false;

			var offset = checked((int)(block * BlockSize));
			Array.Copy(data, offset, buffer, 0, length);
			return true;
		}

		public bool WriteBlock(ulong block, uint count, byte[] buffer)
		{
			if (FailWrites || buffer == null || block > TotalBlocks || count > TotalBlocks - block)
				return false;
			var offset = checked((int)(block * BlockSize));
			var length = checked((int)((ulong)count * BlockSize));
			if (buffer.Length < length)
				return false;
			Array.Copy(buffer, 0, data, offset, length);
			return true;
		}
	}
}
