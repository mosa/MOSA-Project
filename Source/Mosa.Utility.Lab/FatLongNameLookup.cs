// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;

namespace Mosa.Utility.Lab;

internal static class FatLongNameLookup
{
	private static readonly int[] CharacterOffsets = [1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30];

	// limine.conf fits in one VFAT entry. Follow the root directory chain so
	// its long entry can be matched even across sector or cluster boundaries.
	public static FatFileLocation FindLimineConfig(FatFileSystem fat, PartitionDeviceDriver partition)
	{
		var boot = partition.ReadBlock(0, 1);
		var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14, 2));
		var fats = boot[16];
		var rootEntries = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(17, 2));
		var sectorsPerFat16 = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22, 2));
		var sectorsPerFat = sectorsPerFat16 != 0 ? sectorsPerFat16 : BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36, 4));
		var previous = new byte[32];

		FatFileLocation Scan(uint sector, uint count)
		{
			for (var offset = 0u; offset < count; offset++)
			{
				var data = partition.ReadBlock(sector + offset, 1);

				for (var at = 0; at < data.Length; at += 32)
				{
					var entry = data.AsSpan(at, 32);

					if (entry[0] == 0)
						return new FatFileLocation();

					if (entry[0] != 0xe5 && entry[11] != 0x0f && Matches(previous, entry))
						return fat.FindEntry(Encoding.ASCII.GetString(entry[..11]));

					entry.CopyTo(previous);
				}
			}

			return new FatFileLocation();
		}

		if (fat.FATType != FatType.FAT32)
		{
			var rootSector = (uint)reserved + (uint)fats * sectorsPerFat;

			return Scan(rootSector, (uint)(rootEntries * 32 + 511) / 512);
		}

		var cluster = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(44, 4));
		var visited = new HashSet<uint>();

		while (cluster >= 2 && cluster < 0x0ffffff0 && visited.Add(cluster))
		{
			var found = Scan(fat.GetSectorByCluster(cluster), fat.SectorsPerCluster);

			if (found.IsValid)
				return found;

			var byteOffset = checked(cluster * 4);
			var fatSector = partition.ReadBlock((uint)reserved + byteOffset / 512, 1);
			cluster = BinaryPrimitives.ReadUInt32LittleEndian(fatSector.AsSpan((int)(byteOffset % 512), 4)) & 0x0fffffff;
		}

		if (cluster < 0x0ffffff8)
			throw new InvalidDataException("Invalid FAT root directory chain.");

		return new FatFileLocation();
	}

	private static bool Matches(ReadOnlySpan<byte> longEntry, ReadOnlySpan<byte> shortEntry)
	{
		if (longEntry[0] != 0x41 || longEntry[11] != 0x0f || longEntry[12] != 0 || longEntry[26] != 0 || longEntry[27] != 0)
			return false;

		byte checksum = 0;

		for (var i = 0; i < 11; i++)
			checksum = (byte)(((checksum & 1) << 7) + (checksum >> 1) + shortEntry[i]);

		if (longEntry[13] != checksum)
			return false;

		const string name = "limine.conf";

		for (var i = 0; i < CharacterOffsets.Length; i++)
		{
			var actual = BinaryPrimitives.ReadUInt16LittleEndian(longEntry.Slice(CharacterOffsets[i], 2));
			var expected = i < name.Length ? char.ToUpperInvariant(name[i]) : i == name.Length ? 0 : 0xffff;

			if (char.ToUpperInvariant((char)actual) != expected)
				return false;
		}

		return true;
	}
}
