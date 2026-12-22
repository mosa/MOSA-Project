// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.IO;
using Mosa.DeviceSystem.Misc;

namespace Mosa.FileSystem.FAT;

public partial class FatFileSystem
{
	/// <summary>Reads a page of short-name entries. Cluster zero means the root directory.
	/// Deleted entries, long-name records, labels, and dot entries are excluded. Never writes to disk.</summary>
	public FatDirectoryEntry[] ReadDirectory(uint startCluster, int skip, int count, out bool hasMore)
	{
		if (skip < 0 || count < 1 || count > 256)
			throw new ArgumentOutOfRangeException();
		if (!IsValid || bytesPerSector != 512 || sectorsPerCluster == 0 || totalSectors > partition.BlockCount)
			throw new InvalidOperationException("Invalid FAT geometry.");

		hasMore = false;
		var result = new List<FatDirectoryEntry>();
		var fixedRoot = startCluster == 0 && FATType != FatType.FAT32;
		var cluster = startCluster == 0 ? rootCluster32 : startCluster;
		var visited = new List<uint>();
		var seen = 0;
		var buffer = new byte[512];
		while (true)
		{
			if (!fixedRoot && (cluster < 2 || cluster - 2 >= totalClusters || visited.Contains(cluster) || visited.Count >= 4096))
				throw new InvalidOperationException("Invalid, cyclic, or oversized directory chain.");
			if (!fixedRoot)
				visited.Add(cluster);
			var sector = fixedRoot ? firstRootDirectorySector : GetSectorByCluster(cluster);
			var sectors = fixedRoot ? rootDirSectors : sectorsPerCluster;
			for (var offset = 0u; offset < sectors; offset++)
			{
				ReadDirectoryBlock(sector + offset, buffer);
				var data = new DataBlock(buffer);
				for (var index = 0u; index < entriesPerSector; index++)
				{
					if (fixedRoot && offset * entriesPerSector + index >= rootEntries)
						return result.ToArray();
					var at = index * Entry.EntrySize;
					var first = buffer[at];
					if (first == 0)
						return result.ToArray();
					var attributes = (FatFileAttributes)buffer[at + Entry.FileAttributes];
					if (first == FileNameAttribute.Deleted || attributes == FatFileAttributes.LongFileName
						|| (attributes & FatFileAttributes.VolumeLabel) != 0)
						continue;
					var name = ExtractFileName(buffer, at);
					if (name == "." || name == "..")
						continue;
					if (seen++ < skip)
						continue;
					if (result.Count == count)
					{
						hasMore = true;
						return result.ToArray();
					}
					result.Add(new FatDirectoryEntry(name, data.GetUInt32(at + Entry.FileSize), attributes, GetClusterEntry(buffer, index, FATType)));
				}
			}
			if (fixedRoot)
				return result.ToArray();
			var next = ReadDirectoryNextCluster(cluster);
			if (next >= endOfClusterMark)
				return result.ToArray();
			var reserved = FATType == FatType.FAT32 ? 0x0FFFFFF0u : reservedClusterMark;
			if (next < 2 || next >= reserved)
				throw new InvalidOperationException("Invalid directory cluster link.");
			cluster = next;
		}
	}

	private void ReadDirectoryBlock(uint sector, byte[] buffer)
	{
		if (sector >= totalSectors || sector >= partition.BlockCount || !partition.ReadBlock(sector, 1, buffer))
			throw new InvalidOperationException("Unable to read FAT directory.");
	}

	private uint ReadDirectoryNextCluster(uint cluster)
	{
		var at = FATType == FatType.FAT12 ? cluster + cluster / 2 : cluster * (FATType == FatType.FAT16 ? 2u : 4u);
		var width = FATType == FatType.FAT32 ? 4u : 2u;
		if ((ulong)at + width > (ulong)sectorsPerFat * bytesPerSector)
			throw new InvalidOperationException("Cluster outside FAT table.");
		var buffer = new byte[512];
		ReadDirectoryBlock(reservedSectors + at / bytesPerSector, buffer);
		var position = at % bytesPerSector;
		uint value = 0;
		for (var i = 0u; i < width; i++)
		{
			if (position + i == bytesPerSector)
				ReadDirectoryBlock(reservedSectors + at / bytesPerSector + 1, buffer);
			value |= (uint)buffer[(position + i) % bytesPerSector] << (int)(i * 8);
		}
		if (FATType == FatType.FAT12)
			return (cluster % 2 == 0 ? value : value >> 4) & 0xFFF;
		return FATType == FatType.FAT32 ? value & 0x0FFFFFFF : value;
	}
}
