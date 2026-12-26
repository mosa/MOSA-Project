// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.FileSystem.FAT;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class Fat32ImageSizingTests
{
	[Theory]
	[InlineData(ImageFirmware.Bios, 2048u)]
	[InlineData(ImageFirmware.Uefi, 2081u)]
	public void PublicSizingReportsMinimumPartitionAndWholeImageBlocks(ImageFirmware firmware, uint overhead)
	{
		var options = new BootImageOptions { ImageFirmware = firmware };

		var minimumPartition = Fat32ImageSizing.GetMinimumPartitionBlocks(options);
		var minimumImage = Fat32ImageSizing.GetMinimumImageBlocks(options);

		Assert.Equal(0u, minimumPartition % 2048);
		Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, minimumPartition,
			out _, out _, out var partitionClusterCount));
		Assert.True(partitionClusterCount >= 65525);
		Assert.False(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, minimumPartition - 2048,
			out _, out _, out _));
		Assert.Equal(0u, minimumImage % 2048);
		Assert.True(minimumImage >= overhead + 66600u);
		var imagePartitionBlocks = minimumImage - overhead;
		Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, imagePartitionBlocks,
			out _, out _, out var imagePartitionClusterCount));
		Assert.True(imagePartitionClusterCount >= 65525);
		Assert.False(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, imagePartitionBlocks - 2048,
			out _, out _, out _));
	}

	[Fact]
	public void FormatterGeometryRejectsTheSectorImmediatelyBelowFat32Minimum()
	{
		Assert.False(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, 66599,
			out _, out _, out _));
		Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, 66600,
			out var sectorsPerCluster, out var sectorsPerFat, out var clusterCount));
		Assert.Equal((byte)1, sectorsPerCluster);
		Assert.Equal(517u, sectorsPerFat);
		Assert.Equal(65534u, clusterCount);
	}

	[Fact]
	public void SizingCrossesTheOneSectorPerClusterBoundaryForLargePayload()
	{
		const uint lastOneSectorPartition = 532479;
		Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, lastOneSectorPartition,
			out var lastClusterSectors, out _, out var lastClusterCount));
		Assert.Equal((byte)1, lastClusterSectors);

		// Reuse a single array because sizing only reads each file's length.
		var payload = new byte[1024 * 1024];
		var fileCount = (int)(lastClusterCount / (payload.Length / 512)) + 1;
		var options = new BootImageOptions { ImageFirmware = ImageFirmware.Uefi };
		for (var index = 0; index < fileCount; index++)
			options.IncludeFiles.Add(new IncludeFile($"F{index:D7}.BIN", payload));

		var minimumPartition = Fat32ImageSizing.GetMinimumPartitionBlocks(options);

		Assert.True(minimumPartition > lastOneSectorPartition);
		Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, minimumPartition,
			out var sectorsPerCluster, out _, out var clusterCount));
		Assert.Equal((byte)8, sectorsPerCluster);
		var clusterBytes = (ulong)sectorsPerCluster * 512;
		var fileClusters = ((ulong)payload.Length + clusterBytes - 1) / clusterBytes;
		Assert.True(clusterCount >= fileClusters * (ulong)fileCount + 1, "The payload and FAT32 root directory must each have a cluster.");
	}

	[Fact]
	public void SizingAccountsForDirectoryClustersAndCaseInsensitiveUefiPaths()
	{
		const int payloadClusters = 68518;
		var payload = GC.AllocateUninitializedArray<byte>(payloadClusters * 512);
		var rootFileOptions = new BootImageOptions { ImageFirmware = ImageFirmware.Uefi };
		rootFileOptions.IncludeFiles.Add(new IncludeFile("PAYLOAD.BIN", payload));

		var nestedOptions = new BootImageOptions { ImageFirmware = ImageFirmware.Uefi };
		nestedOptions.IncludeFiles.Add(new IncludeFile("EFI/BOOT/PAYLOAD.BIN", payload));
		var mixedCaseOptions = new BootImageOptions { ImageFirmware = ImageFirmware.Uefi };
		mixedCaseOptions.IncludeFiles.Add(new IncludeFile("Efi/Boot/PAYLOAD.BIN", payload));
		mixedCaseOptions.IncludeFiles.Add(new IncludeFile("EFI/BOOT/EMPTY.TXT", Array.Empty<byte>()));

		var rootMinimum = Fat32ImageSizing.GetMinimumPartitionBlocks(rootFileOptions);
		var nestedMinimum = Fat32ImageSizing.GetMinimumPartitionBlocks(nestedOptions);
		var mixedCaseMinimum = Fat32ImageSizing.GetMinimumPartitionBlocks(mixedCaseOptions);

		Assert.Equal(0u, rootMinimum % 2048);
		Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, rootMinimum,
			out _, out _, out var rootClusterCount));
		Assert.True(rootClusterCount >= 65525);
		Assert.True(nestedMinimum > rootMinimum,
			"The nested UEFI directories need separate FAT32 clusters in addition to the file data.");
		Assert.Equal(nestedMinimum, mixedCaseMinimum);
	}
}
