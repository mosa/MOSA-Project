// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Mosa.FileSystem.FAT.Vfs;
using Mosa.FileSystem.VFS;
using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class FatFileSystemTests
{
	[Theory]
	[InlineData("")]
	[InlineData(null)]
	public void Fat32WithoutLabelUsesNoNameAndEmptyRoot(string label)
	{
		var disk = new MemoryPartition(70000);
		var fat = new FatFileSystem(disk);
		Assert.True(fat.Format(new FatSettings { FATType = FatType.FAT32, VolumeLabel = label }));
		var boot = disk.ReadBlock(0, 1);
		Assert.Equal("NO NAME    ", System.Text.Encoding.ASCII.GetString(boot, 71, 11));
		Assert.Equal(boot, disk.ReadBlock(6, 1));
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var fatSize = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
		Assert.All(disk.ReadBlock(reserved + boot[16] * fatSize, boot[13]), value => Assert.Equal(0, value));
		Assert.Empty(fat.ReadDirectory(0, 0, 10, out _));
	}

	[Theory]
	[InlineData(FatType.FAT12, 8192u)]
	[InlineData(FatType.FAT16, 65536u)]
	[InlineData(FatType.FAT32, 70000u)]
	public void StreamsSeekTruncateAndFlushOnDispose(FatType type, uint blocks)
	{
		var disk = new MemoryPartition(blocks);
		var fat = Format(disk, type);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		var payload = Enumerable.Range(0, 5000).Select(i => (byte)(i * 17)).ToArray();
		using (var stream = new FatFileStream(fat, location))
			stream.Write(payload, 0, payload.Length);

		location = fat.FindEntry("TEST.BIN");
		using (var stream = new FatFileStream(fat, location))
		{
			stream.Seek(1, SeekOrigin.Begin);
			Assert.Equal(payload[1], stream.ReadByte());
			stream.Seek(fat.ClusterSizeInBytes, SeekOrigin.Begin);
			Assert.Equal(payload[fat.ClusterSizeInBytes], stream.ReadByte());
			stream.Seek(0, SeekOrigin.Begin);
			Assert.Equal(payload[0], stream.ReadByte());
			stream.SetLength(0);
			stream.WriteByte(42);
		}

		location = fat.FindEntry("TEST.BIN");
		using var reopened = new FatFileStream(fat, location);
		Assert.Equal(1, reopened.Length);
		Assert.Equal(42, reopened.ReadByte());
		Assert.Equal(-1, reopened.ReadByte());
	}

	[Theory]
	[InlineData(FatType.FAT12, 8192u)]
	[InlineData(FatType.FAT16, 65536u)]
	[InlineData(FatType.FAT32, 70000u)]
	public void DuplicateNamesUseSameEntry(FatType type, uint blocks)
	{
		var fat = Format(new MemoryPartition(blocks), type);
		var first = fat.CreateFile("test.txt", FatFileAttributes.Archive);
		var second = fat.CreateFile("TEST.TXT", FatFileAttributes.Archive);
		Assert.True(first.IsValid);
		Assert.Equal(first.DirectorySector, second.DirectorySector);
		Assert.Equal(first.DirectorySectorIndex, second.DirectorySectorIndex);
		Assert.Single(fat.ReadDirectory(0, 0, 10, out _));
	}

	[Fact]
	public void Fat32RootDirectoryExpands()
	{
		var fat = Format(new MemoryPartition(70000), FatType.FAT32);
		for (var index = 0; index < 40; index++)
			Assert.True(fat.CreateFile($"F{index}.TXT", FatFileAttributes.Archive).IsValid);
		Assert.Equal(40, fat.ReadDirectory(0, 0, 100, out _).Length);
		Assert.True(fat.FindEntry("F39.TXT").IsValid);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void Fat32UsesActiveFatAndUpdatesFsInfoOnAllocationAndFree(int activeIndex)
	{
		var disk = new MemoryPartition(70000);
		Format(disk, FatType.FAT32);
		var boot = disk.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var fatSize = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
		var activeSector = reserved + (uint)activeIndex * fatSize;
		var inactiveSector = reserved + (uint)(1 - activeIndex) * fatSize;
		var active = disk.ReadBlock(activeSector, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(active.AsSpan(12), 0x0FFFFFFF);
		disk.WriteBlock(activeSector, 1, active);
		var inactive = disk.ReadBlock(inactiveSector, 1);
		BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(40), (ushort)(0x80 | activeIndex));
		disk.WriteBlock(0, 1, boot);
		var info = disk.ReadBlock(1, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(488), 100);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(492), 4);
		disk.WriteBlock(1, 1, info);
		var fat = new FatFileSystem(disk);
		Assert.True(fat.IsValid);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		using (var stream = new FatFileStream(fat, location))
			stream.WriteByte(42);
		location = fat.FindEntry("TEST.BIN");
		Assert.Equal(4u, location.FirstCluster);
		Assert.Equal(inactive, disk.ReadBlock(inactiveSector, 1));
		info = disk.ReadBlock(1, 1);
		Assert.Equal(99u, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(488)));
		fat.Delete(location.FirstCluster, location.DirectorySector, location.DirectorySectorIndex);
		info = disk.ReadBlock(1, 1);
		Assert.Equal(100u, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(488)));
		Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(492)));
		Assert.Equal(inactive, disk.ReadBlock(inactiveSector, 1));
	}

	[Fact]
	public void RejectsInvalidFat32ActiveFatIndex()
	{
		var disk = new MemoryPartition(70000);
		Format(disk, FatType.FAT32);
		var boot = disk.ReadBlock(0, 1);
		BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(40), 0x82);
		disk.WriteBlock(0, 1, boot);
		Assert.False(new FatFileSystem(disk).IsValid);
	}

	[Fact]
	public void MirroredFat32UpdatesFsInfoAcrossFilesystemInstances()
	{
		var disk = new MemoryPartition(70000);
		Format(disk, FatType.FAT32);
		var info = disk.ReadBlock(1, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(488), 100);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(492), 3);
		disk.WriteBlock(1, 1, info);
		var first = new FatFileSystem(disk);
		var second = new FatFileSystem(disk);
		var one = first.CreateFile("ONE.BIN", FatFileAttributes.Archive);
		var two = second.CreateFile("TWO.BIN", FatFileAttributes.Archive);
		using (var stream = new FatFileStream(first, one))
			stream.WriteByte(1);
		using (var stream = new FatFileStream(second, two))
			stream.WriteByte(2);
		info = disk.ReadBlock(1, 1);
		Assert.Equal(98u, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(488)));
		var boot = disk.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var fatSize = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
		Assert.Equal(disk.ReadBlock(reserved, 1), disk.ReadBlock(reserved + fatSize, 1));
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void FailedFsInfoWriteDoesNotCommitFatAllocation(int failedAttempt)
	{
		var disk = new MemoryPartition(70000);
		var fat = Format(disk, FatType.FAT32);
		var info = disk.ReadBlock(1, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(488), 100);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(492), 3);
		disk.WriteBlock(1, 1, info);
		var location = fat.CreateFile("FAIL.BIN", FatFileAttributes.Archive);
		var boot = disk.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var fatSize = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
		var before = disk.ReadBlock(reserved, 1);
		disk.FailWriteBlock = 1;
		disk.FailWriteOnMatch = failedAttempt;
		using var stream = new FatFileStream(fat, location);
		Assert.Throws<IOException>(() => stream.WriteByte(1));
		Assert.Equal(before, disk.ReadBlock(reserved, 1));
		Assert.Equal(before, disk.ReadBlock(reserved + fatSize, 1));
		info = disk.ReadBlock(1, 1);
		Assert.Equal(failedAttempt == 1 ? 100u : uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(488)));
	}

	[Fact]
	public void FatWriteFailureLeavesFsInfoUnknownAndRestoresMirrors()
	{
		var disk = new MemoryPartition(70000);
		var fat = Format(disk, FatType.FAT32);
		var info = disk.ReadBlock(1, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(488), 100);
		BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(492), 3);
		disk.WriteBlock(1, 1, info);
		var location = fat.CreateFile("FAIL.BIN", FatFileAttributes.Archive);
		var boot = disk.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var fatSize = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
		var before = disk.ReadBlock(reserved, 1);
		disk.FailWriteBlock = reserved + fatSize;
		using var stream = new FatFileStream(fat, location);
		Assert.Throws<InvalidOperationException>(() => stream.WriteByte(1));
		Assert.Equal(before, disk.ReadBlock(reserved, 1));
		Assert.Equal(before, disk.ReadBlock(reserved + fatSize, 1));
		info = disk.ReadBlock(1, 1);
		Assert.Equal(uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(488)));
		Assert.Equal(uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(492)));
	}

	[Fact]
	public void FsInfoUsesConfiguredSectorAndPreservesUnknownCount()
	{
		var disk = new MemoryPartition(70000);
		Format(disk, FatType.FAT32);
		var info = disk.ReadBlock(1, 1);
		disk.WriteBlock(3, 1, info);
		var boot = disk.ReadBlock(0, 1);
		BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(48), 3);
		disk.WriteBlock(0, 1, boot);
		var fat = new FatFileSystem(disk);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		using (var stream = new FatFileStream(fat, location))
			stream.WriteByte(1);
		location = fat.FindEntry("TEST.BIN");
		fat.Delete(location.FirstCluster, location.DirectorySector, location.DirectorySectorIndex);
		var updated = disk.ReadBlock(3, 1);
		Assert.Equal(uint.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(updated.AsSpan(488)));
		Assert.Equal(location.FirstCluster, BinaryPrimitives.ReadUInt32LittleEndian(updated.AsSpan(492)));
		Assert.Equal(info, disk.ReadBlock(1, 1));
	}

	[Fact]
	public void InvalidFsInfoSignatureIsNotOverwritten()
	{
		var disk = new MemoryPartition(70000);
		Format(disk, FatType.FAT32);
		var info = disk.ReadBlock(1, 1);
		info[0] = 0;
		disk.WriteBlock(1, 1, info);
		var fat = new FatFileSystem(disk);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		using (var stream = new FatFileStream(fat, location))
			stream.WriteByte(1);
		Assert.Equal(info, disk.ReadBlock(1, 1));
	}

	[Fact]
	public void InvalidFsInfoLocationIsRejected()
	{
		var disk = new MemoryPartition(70000);
		Format(disk, FatType.FAT32);
		var boot = disk.ReadBlock(0, 1);
		BinaryPrimitives.WriteUInt16LittleEndian(boot.AsSpan(48), 32);
		disk.WriteBlock(0, 1, boot);
		Assert.False(new FatFileSystem(disk).IsValid);
	}

	[Fact]
	public void RejectsFormattingPartitionLargerThanFatSectorCount()
	{
		var disk = new MemoryPartition((ulong)uint.MaxValue + 1);
		var fat = new FatFileSystem(disk);
		Assert.False(fat.Format(Settings(FatType.FAT32)));
	}

	[Theory]
	[InlineData(FatType.FAT12, 32744u, 4084u)]
	[InlineData(FatType.FAT16, 8768u, 4350u)]
	[InlineData(FatType.FAT16, 8773u, 4352u)]
	[InlineData(FatType.FAT16, 4194144u, 65524u)]
	[InlineData(FatType.FAT32, 66600u, 65534u)]
	public void FormatsValidClusterCountsAtTypeBoundaries(FatType type, uint blocks, uint expectedClusters)
	{
		var disk = new MemoryPartition(blocks);
		var fat = Format(disk, type);
		var boot = disk.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var rootEntries = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(17));
		var fatSize16 = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22));
		var fatSize = fatSize16 != 0 ? fatSize16 : BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
		var rootSectors = (rootEntries * 32u + 511) / 512;
		var clusters = (blocks - reserved - boot[16] * fatSize - rootSectors) / boot[13];

		Assert.Equal(expectedClusters, clusters);
		Assert.True(fat.IsValid);
		var reopened = new FatFileSystem(disk);
		Assert.True(reopened.IsValid);
		Assert.Equal(type, reopened.FATType);
	}

	[Theory]
	[InlineData(FatType.FAT12, 32745u)]
	[InlineData(FatType.FAT16, 4194145u)]
	[InlineData(FatType.FAT16, 8769u)]
	[InlineData(FatType.FAT32, 66599u)]
	public void RejectsInvalidLayoutsWithoutWriting(FatType type, uint blocks)
	{
		var disk = new MemoryPartition(blocks);
		var originalBoot = Enumerable.Repeat((byte)0xA5, 512).ToArray();
		var originalData = Enumerable.Repeat((byte)0x5A, 512).ToArray();
		disk.WriteBlock(0, 1, originalBoot);
		disk.WriteBlock(blocks - 1, 1, originalData);
		var fat = new FatFileSystem(disk);
		var writes = disk.WriteCount;

		Assert.False(fat.Format(Settings(type)));
		Assert.Equal(writes, disk.WriteCount);
		Assert.Equal(originalBoot, disk.ReadBlock(0, 1));
		Assert.Equal(originalData, disk.ReadBlock(blocks - 1, 1));
	}

	[Fact]
	public void RejectedFormatKeepsExistingMountedVolumeUsable()
	{
		var disk = new MemoryPartition(32745);
		var fat = Format(disk, FatType.FAT16);
		var location = fat.CreateFile("KEEP.TXT", FatFileAttributes.Archive);
		using (var stream = new FatFileStream(fat, location))
			stream.WriteByte(42);
		var writes = disk.WriteCount;

		Assert.False(fat.Format(Settings(FatType.FAT12)));
		Assert.Equal(writes, disk.WriteCount);
		Assert.True(fat.IsValid);
		Assert.Equal(FatType.FAT16, fat.FATType);
		using var input = new FatFileStream(fat, fat.FindEntry("KEEP.TXT"));
		Assert.Equal(42, input.ReadByte());
	}

	[Fact]
	public void ReportsFormatAndDataReadFailures()
	{
		var disk = new MemoryPartition(8192);
		var fat = new FatFileSystem(disk);
		disk.FailWrites = true;
		Assert.Throws<IOException>(() => fat.Format(Settings(FatType.FAT12)));
		disk.FailWrites = false;
		fat = Format(disk, FatType.FAT12);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		using (var stream = new FatFileStream(fat, location))
			stream.WriteByte(42);
		location = fat.FindEntry("TEST.BIN");
		using var input = new FatFileStream(fat, location);
		disk.FailReads = true;
		Assert.Throws<IOException>(() => input.ReadByte());
	}

	[Fact]
	public void EnforcesStreamAccessAndValidatesWrites()
	{
		var fat = Format(new MemoryPartition(8192), FatType.FAT12);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		using var stream = new FatFileStream(fat, location.FirstCluster, location.DirectorySector, location.DirectorySectorIndex, FileAccess.Read);
		Assert.True(stream.CanRead);
		Assert.False(stream.CanWrite);
		Assert.Throws<NotSupportedException>(() => stream.WriteByte(1));
		Assert.Throws<ArgumentOutOfRangeException>(() => stream.Write(new byte[1], 0, 2));
	}

	[Fact]
	public void FreedClusterIsNotModifiedAfterTruncate()
	{
		var fat = Format(new MemoryPartition(8192), FatType.FAT12);
		var first = fat.CreateFile("FIRST.BIN", FatFileAttributes.Archive);
		using var stream = new FatFileStream(fat, first);
		stream.WriteByte(11);
		stream.SetLength(0);
		var second = fat.CreateFile("SECOND.BIN", FatFileAttributes.Archive);
		using (var other = new FatFileStream(fat, second))
			other.WriteByte(42);
		stream.WriteByte(99);
		stream.Flush();
		second = fat.FindEntry("SECOND.BIN");
		using var input = new FatFileStream(fat, second);
		Assert.Equal(42, input.ReadByte());
	}

	[Fact]
	public void FailedGrowthDoesNotPublishFileSize()
	{
		var fat = Format(new MemoryPartition(720), FatType.FAT12);
		var location = fat.CreateFile("FULL.BIN", FatFileAttributes.Archive);
		using var stream = new FatFileStream(fat, location);
		Assert.Throws<InvalidOperationException>(() => stream.SetLength(1024 * 1024));
		Assert.Equal(0u, fat.GetFileSize(location.DirectorySector, location.DirectorySectorIndex));
		var other = fat.CreateFile("OTHER.BIN", FatFileAttributes.Archive);
		using var otherStream = new FatFileStream(fat, other);
		otherStream.SetLength(128 * 1024);
		Assert.Equal(128 * 1024, otherStream.Length);
	}

	[Fact]
	public void RejectsUndersizedPartitionBeforeFormatting()
	{
		var fat = new FatFileSystem(new MemoryPartition(8));
		Assert.False(fat.Format(Settings(FatType.FAT12)));
		Assert.False(fat.IsValid);
	}

	[Fact]
	public void RejectsFatTablesTooSmallForDataAndInvalidRootCluster()
	{
		var disk = new MemoryPartition(70000);
		Format(disk, FatType.FAT32);
		var boot = disk.ReadBlock(0, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(36), 1);
		disk.WriteBlock(0, 1, boot);
		Assert.False(new FatFileSystem(disk).IsValid);
		Format(disk, FatType.FAT32);
		boot = disk.ReadBlock(0, 1);
		BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(44), 70000);
		disk.WriteBlock(0, 1, boot);
		Assert.False(new FatFileSystem(disk).IsValid);
	}

	[Fact]
	public void AcceptsLargeFat32TableWithoutArithmeticOverflow()
	{
		var source = new MemoryPartition(70000);
		Format(source, FatType.FAT32);
		var boot = source.ReadBlock(0, 1);
		boot[13] = 8;
		BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(32), 900000000);
		BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(36), 8388608);
		var disk = new MemoryPartition(900000000);
		disk.WriteBlock(0, 1, boot);
		Assert.True(new FatFileSystem(disk).IsValid);
	}

	[Fact]
	public void ReportsDirectoryMetadataWriteFailures()
	{
		var disk = new MemoryPartition(8192);
		var fat = Format(disk, FatType.FAT12);
		disk.FailWrites = true;
		Assert.Throws<IOException>(() => fat.CreateFile("FAIL.TXT", FatFileAttributes.Archive));
	}

	[Fact]
	public void VfsNodeReopensAndDeletesAnAllocatedFile()
	{
		var disk = new MemoryPartition(8192);
		var fat = Format(disk, FatType.FAT12);
		var root = (VfsDirectory)new VfsFileSystem(fat).Root;
		var file = root.Create("TEST.BIN", VfsNodeType.File, null);
		using (var output = (Stream)file.Open(FileAccess.Write, FileShare.None))
			output.WriteByte(42);
		using (var input = (Stream)file.Open(FileAccess.Read, FileShare.None))
			Assert.Equal(42, input.ReadByte());

		var location = fat.FindEntry("TEST.BIN");
		var boot = disk.ReadBlock(0, 1);
		var fatSector = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var offset = (int)(location.FirstCluster + location.FirstCluster / 2);
		root.Delete(file, null);
		var table = disk.ReadBlock(fatSector, 1);
		var pair = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(offset));
		var value = location.FirstCluster % 2 == 0 ? pair & 0x0fff : pair >> 4;
		Assert.Equal(0, value);
	}

	[Fact]
	public void FailedZeroFillDoesNotPublishGrowth()
	{
		var disk = new MemoryPartition(8192);
		var fat = Format(disk, FatType.FAT12);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		using var stream = new FatFileStream(fat, location);
		stream.WriteByte(42);
		stream.Flush();
		location = fat.FindEntry("TEST.BIN");
		disk.FailWriteBlock = fat.GetSectorByCluster(location.FirstCluster);
		Assert.Throws<IOException>(() => stream.SetLength(100));
		Assert.Equal(1u, fat.GetFileSize(location.DirectorySector, location.DirectorySectorIndex));
		Assert.Equal(1, stream.Length);
		disk.FailWriteBlock = null;
	}

	[Fact]
	public void FailedTruncationRefreshesStreamState()
	{
		var disk = new MemoryPartition(8192);
		var fat = Format(disk, FatType.FAT12);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		using var stream = new FatFileStream(fat, location);
		stream.WriteByte(42);
		stream.Flush();
		var boot = disk.ReadBlock(0, 1);
		disk.FailWriteBlock = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		Assert.Throws<IOException>(() => stream.SetLength(0));
		Assert.Equal(0, stream.Length);
		disk.FailWriteBlock = null;
		stream.WriteByte(7);
		stream.Flush();
		using var input = new FatFileStream(fat, fat.FindEntry("TEST.BIN"));
		Assert.Equal(7, input.ReadByte());
	}

	[Fact]
	public void RejectsOverflowingSeekAndWriteAndUseAfterDispose()
	{
		var fat = Format(new MemoryPartition(8192), FatType.FAT12);
		var stream = new FatFileStream(fat, fat.CreateFile("TEST.BIN", FatFileAttributes.Archive));
		stream.Seek(long.MaxValue, SeekOrigin.Begin);
		Assert.Throws<IOException>(() => stream.Seek(1, SeekOrigin.Current));
		Assert.Throws<IOException>(() => stream.WriteByte(1));
		stream.Dispose();
		Assert.Throws<ObjectDisposedException>(() => stream.Read(new byte[1], 0, 1));
		Assert.Throws<ObjectDisposedException>(() => stream.Seek(0, SeekOrigin.Begin));
	}

	[Fact]
	public void KernelFileWritesFlushAndReplaceExistingContents()
	{
		var fat = Format(new MemoryPartition(8192), FatType.FAT12);
		FileManager.Register(fat);
		FileManager.CurrentDrive = 0;
		FileManager.WriteAllBytes("TEST.TXT", [1, 2, 3, 4]);
		Assert.Equal(new byte[] { 1, 2, 3, 4 }, FileManager.ReadAllBytes("TEST.TXT"));
		FileManager.WriteAllText("TEST.TXT", "A");
		Assert.Equal(new byte[] { 65 }, FileManager.ReadAllBytes("TEST.TXT"));
		FileManager.WriteAllLines("TEST.TXT", ["B", "C"]);
		Assert.Equal(new byte[] { 66, 10, 67, 10 }, FileManager.ReadAllBytes("TEST.TXT"));
	}

	[Fact]
	public void FailedMirrorWriteRestoresEarlierFat()
	{
		var disk = new MemoryPartition(8192);
		var fat = Format(disk, FatType.FAT12);
		var location = fat.CreateFile("TEST.BIN", FatFileAttributes.Archive);
		var boot = disk.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var fatSize = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22));
		var before = disk.ReadBlock(reserved, 1);
		disk.FailWriteBlock = (uint)(reserved + fatSize);
		using var stream = new FatFileStream(fat, location);
		Assert.Throws<InvalidOperationException>(() => stream.WriteByte(1));
		Assert.Equal(before, disk.ReadBlock(reserved, 1));
		Assert.Equal(before, disk.ReadBlock((uint)(reserved + fatSize), 1));
	}

	[Fact]
	public void FailedDirectoryInitializationDoesNotPublishEntry()
	{
		var disk = new MemoryPartition(8192);
		var fat = Format(disk, FatType.FAT12);
		disk.FailWriteBlock = fat.GetSectorByCluster(2);
		Assert.Throws<IOException>(() => fat.CreateDirectory("CHILD", 0));
		Assert.False(fat.FindEntry("CHILD").IsValid);
		var boot = disk.ReadBlock(0, 1);
		var table = disk.ReadBlock(BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14)), 1);
		Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(3)) & 0x0fff);
	}

	[Theory]
	[InlineData(FatType.FAT12, 8192u)]
	[InlineData(FatType.FAT16, 65536u)]
	[InlineData(FatType.FAT32, 70000u)]
	public void ConcurrentDistinctFilesPreserveDirectoryAndClusterOwnership(FatType type, uint blocks)
	{
		var disk = new MemoryPartition(blocks);
		var first = Format(disk, type);
		var second = new FatFileSystem(disk);
		const int files = 48;
		var locations = new FatFileLocation[files];
		Parallel.For(0, files, index =>
		{
			var fat = index % 2 == 0 ? first : second;
			var location = fat.CreateFile($"F{index}.BIN", FatFileAttributes.Archive);
			Assert.True(location.IsValid);
			using var stream = new FatFileStream(fat, location);
			var data = Enumerable.Repeat((byte)(index + 1), checked((int)fat.ClusterSizeInBytes * 3)).ToArray();
			stream.Write(data, 0, data.Length);
			locations[index] = location;
		});

		Assert.Equal(files, first.ReadDirectory(0, 0, 100, out _).Length);
		var clusters = new HashSet<uint>();
		for (var index = 0; index < files; index++)
		{
			var location = first.FindEntry($"F{index}.BIN");
			Assert.True(location.IsValid);
			using var stream = new FatFileStream(first, location);
			var data = new byte[checked((int)first.ClusterSizeInBytes * 3)];
			Assert.Equal(data.Length, stream.Read(data, 0, data.Length));
			Assert.All(data, value => Assert.Equal((byte)(index + 1), value));
			for (var clusterIndex = 0u; clusterIndex < 3; clusterIndex++)
				Assert.True(clusters.Add(first.FindNthCluster(location.FirstCluster, clusterIndex)));
			locations[index] = location;
		}

		Parallel.For(0, files / 2, index =>
		{
			var location = locations[index];
			(index % 2 == 0 ? first : second).Delete(location.FirstCluster, location.DirectorySector, location.DirectorySectorIndex);
		});
		Parallel.For(0, files / 2, index =>
		{
			var fat = index % 2 == 0 ? first : second;
			var location = fat.CreateFile($"N{index}.BIN", FatFileAttributes.Archive);
			using var stream = new FatFileStream(fat, location);
			stream.SetLength(fat.ClusterSizeInBytes * 3);
		});
		clusters.Clear();
		for (var index = 0; index < files; index++)
		{
			var name = index < files / 2 ? $"N{index}.BIN" : $"F{index}.BIN";
			var location = first.FindEntry(name);
			Assert.True(location.IsValid);
			for (var clusterIndex = 0u; clusterIndex < 3; clusterIndex++)
				Assert.True(clusters.Add(first.FindNthCluster(location.FirstCluster, clusterIndex)));
		}
		var boot = disk.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
		var fatSize16 = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22));
		var fatSize = fatSize16 != 0 ? fatSize16 : BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
		Assert.Equal(disk.ReadBlock(reserved, fatSize), disk.ReadBlock(reserved + fatSize, fatSize));
	}

	private static FatSettings Settings(FatType type) => new() { FATType = type, VolumeLabel = "TEST" };

	private static FatFileSystem Format(MemoryPartition disk, FatType type)
	{
		var fat = new FatFileSystem(disk);
		Assert.True(fat.Format(Settings(type)));
		Assert.Equal(type, fat.FATType);
		return fat;
	}

	private sealed class MemoryPartition : IPartitionDevice
	{
		private readonly Dictionary<ulong, byte[]> blocks = new();
		private readonly object sync = new();
		private int matchingWrites;
		public MemoryPartition(ulong count) => BlockCount = count;
		public ulong StartBlock => 0;
		public ulong BlockCount { get; }
		public uint BlockSize => 512;
		public bool CanWrite => true;
		public bool FailWrites { get; set; }
		public bool FailReads { get; set; }
		public uint? FailWriteBlock { get; set; }
		public int WriteCount { get; private set; }
		public int? FailWriteOnMatch { get; set; }

		public byte[] ReadBlock(ulong block, uint count)
		{
			var data = new byte[count * BlockSize];
			if (!ReadBlock(block, count, data))
				throw new IOException("Read failed.");
			return data;
		}

		public bool ReadBlock(ulong block, uint count, byte[] data)
		{
			lock (sync)
			{
				if (FailReads || (ulong)block + count > BlockCount)
					return false;
				for (uint index = 0; index < count; index++)
					if (blocks.TryGetValue(block + index, out var source))
						Array.Copy(source, 0, data, index * BlockSize, BlockSize);
					else
						Array.Clear(data, (int)(index * BlockSize), (int)BlockSize);
				return true;
			}
		}

		public bool WriteBlock(ulong block, uint count, byte[] data)
		{
			lock (sync)
			{
				WriteCount++;
				if (FailWrites || (ulong)block + count > BlockCount)
					return false;
				if (FailWriteBlock.HasValue && FailWriteBlock.Value >= block && (ulong)FailWriteBlock.Value < (ulong)block + count
					&& (!FailWriteOnMatch.HasValue || ++matchingWrites == FailWriteOnMatch.Value))
					return false;
				for (uint index = 0; index < count; index++)
				{
					var target = new byte[BlockSize];
					Array.Copy(data, index * BlockSize, target, 0, BlockSize);
					blocks[block + index] = target;
				}
				return true;
			}
		}
	}
}
