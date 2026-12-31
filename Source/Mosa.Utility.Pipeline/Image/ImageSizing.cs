// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.FileSystem.FAT;

namespace Mosa.Utility.Pipeline.Image;

/// <summary>
/// FAT32 sizing for the image generator: the silent minimum of the
/// specification (65,525 clusters, §8.2), and the size a set of files
/// needs. Sizes are in 512-byte sectors.
/// </summary>
internal static class ImageSizing
{
	public const int SectorSize = 512;
	public const long SectorsPerMiB = 2048;
	public const int MinimumClusters = 65525;

	private static long fat32MinimumSectors = -1;

	/// <summary>
	/// The smallest whole-MiB sector count whose FAT32 geometry has at
	/// least the minimum cluster count.
	/// </summary>
	public static long Fat32MinimumSectors()
	{
		if (fat32MinimumSectors >= 0)
			return fat32MinimumSectors;

		for (var sectors = SectorsPerMiB; sectors <= 4096 * SectorsPerMiB; sectors += SectorsPerMiB)
		{
			if (FatFileSystem.TryGetFormatGeometry(FatType.FAT32, (uint)sectors, out _, out _, out var clusters) && clusters >= MinimumClusters)
			{
				fat32MinimumSectors = sectors;
				return sectors;
			}
		}

		throw new InvalidOperationException("No FAT32 geometry reaches the minimum cluster count of 65,525.");
	}

	/// <summary>
	/// The sector count that holds the given files (each rounded up to
	/// whole clusters, plus one cluster per directory), at least
	/// <paramref name="minimumSectors"/>.
	/// </summary>
	public static long ContentSectors(IReadOnlyList<long> fileLengths, int directoryCount, long minimumSectors)
	{
		var sectors = Math.Max(minimumSectors, SectorsPerMiB);

		for (var iteration = 0; iteration < 8192; iteration++)
		{
			if (!FatFileSystem.TryGetFormatGeometry(FatType.FAT32, (uint)sectors, out var sectorsPerCluster, out _, out var clusters)
				|| clusters < MinimumClusters)
			{
				sectors += SectorsPerMiB;
				continue;
			}

			var clusterBytes = (long)sectorsPerCluster * SectorSize;
			long needed = directoryCount + 2; // directories, plus slack for the volume label and growth

			foreach (var length in fileLengths)
				needed += (length + clusterBytes - 1) / clusterBytes;

			if (clusters >= needed)
				return sectors;

			var delta = (needed - clusters) * sectorsPerCluster;
			sectors += Math.Max(SectorsPerMiB, (delta + SectorsPerMiB - 1) / SectorsPerMiB * SectorsPerMiB);
		}

		throw new InvalidOperationException("The content cannot be fitted into a FAT32 partition.");
	}

	/// <summary>
	/// The content length of a virtual file. When the source cannot say,
	/// the content is read once to count it.
	/// </summary>
	public static long GetLength(VirtualFile file)
	{
		if (file.Length is { } length)
			return length;

		using var stream = file.OpenRead();
		var buffer = new byte[81920];
		long total = 0;
		int read;

		while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
			total += read;

		return total;
	}
}
