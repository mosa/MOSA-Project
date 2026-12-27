// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.FileSystem.FAT;

namespace Mosa.Utility.BootImage;

/// <summary>Calculates FAT32 image capacity before creating or replacing an image.</summary>
public static class Fat32ImageSizing
{
	private const uint SectorSize = 512;
	private const uint SectorsPerMiB = 2048;

	/// <summary>Returns the minimum whole-MiB partition size in 512-byte sectors for the included files.</summary>
	public static uint GetMinimumPartitionBlocks(BootImageOptions options) => FindMinimum(options, 0, SectorsPerMiB);

	/// <summary>Returns the minimum whole-MiB image size in 512-byte sectors, including partition metadata.</summary>
	public static uint GetMinimumImageBlocks(BootImageOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		return FindMinimum(options, GetPartitionOverhead(options.ImageFirmware), SectorsPerMiB);
	}

	internal static uint GetPartitionOverhead(ImageFirmware firmware) => firmware switch
	{
		ImageFirmware.Bios => GuidPartitionTable.PartitionStartLba,
		ImageFirmware.Uefi => GuidPartitionTable.PartitionStartLba + GuidPartitionTable.BackupBlockCount,
		_ => throw new ArgumentOutOfRangeException(nameof(firmware), firmware, "Unsupported image firmware.")
	};

	internal static bool Fits(BootImageOptions options, uint partitionBlocks)
	{
		if (!FatFileSystem.TryGetFormatGeometry(FatType.FAT32, partitionBlocks, out var sectorsPerCluster, out _, out var clusters))
			return false;

		var clusterBytes = (ulong)sectorsPerCluster * SectorSize;
		var directories = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase) { [string.Empty] = string.IsNullOrEmpty(options.VolumeLabel) ? 0u : 1u };
		ulong required = 0;

		foreach (var file in options.IncludeFiles)
		{
			ArgumentNullException.ThrowIfNull(file);
			ArgumentNullException.ThrowIfNull(file.Content);
			ArgumentException.ThrowIfNullOrEmpty(file.Filename);
			required += ((ulong)file.Content.Length + clusterBytes - 1) / clusterBytes;

			var directory = string.Empty;
			if (options.ImageFirmware == ImageFirmware.Uefi)
			{
				var parts = file.Filename.Split(['/', '\\'], StringSplitOptions.None);
				if (parts.Any(string.IsNullOrEmpty))
					throw new ArgumentException($"Invalid image path: {file.Filename}");

				for (var index = 0; index < parts.Length - 1; index++)
				{
					var path = directory.Length == 0 ? parts[index] : directory + "/" + parts[index];
					if (!directories.ContainsKey(path))
					{
						directories[directory]++;
						directories.Add(path, 2);
					}

					directory = path;
				}
			}

			directories[directory]++;
			var rootName = options.ImageFirmware == ImageFirmware.Uefi ? file.Filename : Path.GetFileName(file.Filename);
			if (options.RootLongFileNames && directory.Length == 0 && Generator.NeedsLongFileName(rootName))
				directories[directory] += (ulong)((rootName.Length + 12) / 13);
		}

		var entriesPerCluster = clusterBytes / 32;
		foreach (var entries in directories.Values)
			required += Math.Max(1UL, (entries + entriesPerCluster - 1) / entriesPerCluster);

		return required <= clusters;
	}

	private static uint FindMinimum(BootImageOptions options, uint overhead, uint quantum)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(options.IncludeFiles);
		if (options.FileSystem != FileSystem.FAT32)
			throw new ArgumentException("FAT32 sizing requires FAT32 image options.", nameof(options));

		var maximumPartition = uint.MaxValue - overhead;
		uint first = 0;
		// Capacity can drop at a cluster-size transition, so search each region separately.
		while (first <= maximumPartition)
		{
			var clusterSectors = FatFileSystem.GetSectorsPerClusterByTotalSectors(FatType.FAT32, first);
			uint low = first;
			uint high = maximumPartition;
			while (low < high)
			{
				var middle = low + (uint)(((ulong)high - low + 1) / 2);
				if (FatFileSystem.GetSectorsPerClusterByTotalSectors(FatType.FAT32, middle) == clusterSectors)
					low = middle;
				else
					high = middle - 1;
			}

			var last = low;
			if (clusterSectors != 0)
			{
				var firstUnit = ((ulong)first + overhead + quantum - 1) / quantum;
				var lastUnit = Math.Min(((ulong)last + overhead) / quantum, (ulong)uint.MaxValue / quantum);
				if (firstUnit <= lastUnit && Fits(options, (uint)(lastUnit * quantum - overhead)))
				{
					var left = firstUnit;
					var right = lastUnit;
					while (left < right)
					{
						var middle = left + (right - left) / 2;
						if (Fits(options, (uint)(middle * quantum - overhead)))
							right = middle;
						else
							left = middle + 1;
					}

					return (uint)(left * quantum);
				}
			}

			if (last == maximumPartition)
				break;

			first = last + 1;
		}

		throw new ArgumentException("The included files cannot fit in a supported FAT32 image.", nameof(options));
	}
}
