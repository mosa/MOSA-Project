// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.IO;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Misc;
using Mosa.FileSystem.FAT.Vfs;
using Mosa.FileSystem.VFS;

namespace Mosa.FileSystem.FAT;

#region Constants

/// <summary>
/// Boot Sector
/// </summary>
internal struct BootSector
{
	internal const uint JumpInstruction = 0x00; // 3
	internal const uint EOMName = 0x03; // 8 - "IBM  3.3", "MSDOS5.0", "MSWIN4.1", "FreeDOS"
	internal const uint BytesPerSector = 0x0B;  // 2 - common value 512
	internal const uint SectorsPerCluster = 0x0D;   // 1 - valid 1 to 128
	internal const uint ReservedSectors = 0x0E; // 2 - 1 for FAT12/FAT16, usually 32 for FAT32
	internal const uint FatAllocationTables = 0x10; // 1 - always 2
	internal const uint MaxRootDirEntries = 0x11; // 2
	internal const uint TotalSectors16 = 0x13;  // 2
	internal const uint MediaDescriptor = 0x15; // 1
	internal const uint SectorsPerFAT = 0x16; // 2
	internal const uint SectorsPerTrack = 0x18; // 2
	internal const uint NumberOfHeads = 0x1A;   // 2
	internal const uint HiddenSectors = 0x1C; // 4
	internal const uint TotalSectors32 = 0x20; // 4

	// Extended BIOS Parameter Block

	internal const uint PhysicalDriveNbr = 0x24; // 1
	internal const uint ReservedCurrentHead = 0x25; // 1
	internal const uint ExtendedBootSignature = 0x26; // 1 // value: 0x29 or 0x28
	internal const uint IDSerialNumber = 0x27; // 4
	internal const uint VolumeLabel = 0x2B; // 11
	internal const uint FATType = 0x36; // 8 - padded with blanks (0x20) "FAT12"; "FAT16"
	internal const uint OSBootCode = 0x3E; // 448 - Operating system boot code
	internal const uint BootSectorSignature = 0x1FE; // 2 - value: 0x55 0xaa

	// FAT32

	internal const uint FAT32_SectorPerFAT = 0x24; // 4
	internal const uint FAT32_Flags = 0x28; // 2
	internal const uint FAT32_Version = 0x2A; // 2
	internal const uint FAT32_ClusterNumberOfRoot = 0x2C; // 4
	internal const uint FAT32_SectorFSInformation = 0x30; // 2
	internal const uint FAT32_SecondBootSector = 0x32; // 2
	internal const uint FAT32_Reserved1 = 0x34; // 12
	internal const uint FAT32_PhysicalDriveNbr = 0x40; // 1
	internal const uint FAT32_Reserved2 = 0x41; // 1
	internal const uint FAT32_ExtendedBootSignature = 0x42; // 1
	internal const uint FAT32_IDSerialNumber = 0x43; // 4
	internal const uint FAT32_VolumeLabel = 0x47; // 2
	internal const uint FAT32_FATType = 0x52; // 2
	internal const uint FAT32_OSBootCode = 0x5A; // 2
}

/// <summary>
/// FSInfo
/// </summary>
internal struct FSInfo
{
	internal const uint FSI_LeadSignature = 0x00; // 4 - always 0x41615252
	internal const uint FSI_Reserved1 = 0x04; // 480 - always 0
	internal const uint FSI_StructureSigature = 484; // 4 - always 0x61417272
	internal const uint FSI_FreeCount = 488; // 4
	internal const uint FSI_NextFree = 492; // 4
	internal const uint FSI_Reserved2 = 496; // 4 - always 0
	internal const uint FSI_TrailSignature = 508; // 4 - always 0xAA550000
	internal const uint FSI_TrailSignature2 = 510; // 4 - always 0xAA55
}

/// <summary>
/// Entry
/// </summary>
internal struct Entry
{
	internal const uint DOSName = 0x00; // 8
	internal const uint DOSExtension = 0x08;    // 3
	internal const uint FileAttributes = 0x0B;  // 1
	internal const uint Reserved = 0x0C;    // 1
	internal const uint CreationTimeFine = 0x0D; // 1
	internal const uint CreationTime = 0x0E; // 2
	internal const uint CreationDate = 0x10; // 2
	internal const uint LastAccessDate = 0x12; // 2
	internal const uint EAIndex = 0x14; // 2
	internal const uint LastModifiedTime = 0x16; // 2
	internal const uint LastModifiedDate = 0x18; // 2
	internal const uint FirstCluster = 0x1A; // 2
	internal const uint FileSize = 0x1C; // 4
	internal const uint EntrySize = 32;
}

/// <summary>
/// FileName Attribute
/// </summary>
internal struct FileNameAttribute
{
	internal const uint LastEntry = 0x00;
	internal const uint Escape = 0x05;  // special msdos hack where 0x05 really means 0xE5 (since 0xE5 was already used for delete)
	internal const uint Dot = 0x2E;
	internal const uint Deleted = 0xE5;
}

#endregion Constants

/// <summary>
/// Fat File System
/// </summary>
/// <remarks>
/// Metadata operations are serialized for instances sharing the same partition object, provided the platform monitor works.
/// Do not access the same volume through different partition objects or raw block I/O concurrently.
/// Close streams and discard other filesystem instances before formatting. Concurrent access to the same file or stream
/// and deletion of a directory while it is in use require external coordination.
/// </remarks>
public partial class FatFileSystem : GenericFileSystem
{
	/// <summary>
	/// The end of cluster mark
	/// </summary>
	private uint endOfClusterMark;

	/// <summary>
	/// The bad cluster mark
	/// </summary>
	private uint badClusterMark;

	/// <summary>
	/// The reserved cluster mark
	/// </summary>
	private uint reservedClusterMark;

	/// <summary>
	/// The fat mask
	/// </summary>
	private uint fatMask;

	/// <summary>
	/// The bytes per sector
	/// </summary>
	private uint bytesPerSector;

	/// <summary>
	/// The sectors per cluster
	/// </summary>
	private byte sectorsPerCluster;

	/// <summary>
	/// The reserved sectors
	/// </summary>
	private uint reservedSectors;

	/// <summary>
	/// The NBR fats
	/// </summary>
	private byte nbrFats;

	private uint sectorsPerFat;

	/// <summary>
	/// The root entries
	/// </summary>
	private uint rootEntries;

	/// <summary>
	/// The total clusters
	/// </summary>
	private uint totalClusters;

	/// <summary>
	/// The root dir sectors
	/// </summary>
	private uint rootDirSectors;

	/// <summary>
	/// The first data sector
	/// </summary>
	private uint firstDataSector;

	/// <summary>
	/// The total sectors
	/// </summary>
	private uint totalSectors;

	/// <summary>
	/// The data sectors
	/// </summary>
	private uint dataSectors;

	/// <summary>
	/// The data area start
	/// </summary>
	private uint dataAreaStart;

	/// <summary>
	/// The entries per sector
	/// </summary>
	private uint entriesPerSector;

	/// <summary>
	/// The first root directory sector
	/// </summary>
	private uint firstRootDirectorySector;

	/// <summary>
	/// The root cluster32
	/// </summary>
	private uint rootCluster32;

	/// <summary>
	/// The fat entries
	/// </summary>
	private uint fatEntries;

	private uint activeFat;
	private bool mirrorFats;
	private uint fsInfoSector;

	/// <summary>
	/// Gets the type of the FAT.
	/// </summary>
	/// <value>The type of the FAT.</value>
	public FatType FATType { get; private set; }

	/// <summary>
	/// Initializes a new instance of the <see cref="FatFileSystem"/> class.
	/// </summary>
	/// <param name="partition">The partition.</param>
	public FatFileSystem(IPartitionDevice partition)
		: base(partition)
	{
		lock (SyncRoot)
			ReadBootSector();
	}

	/// <summary>
	/// Gets the type of the settings.
	/// </summary>
	/// <value>The type of the settings.</value>
	public GenericFileSystemSettings SettingsType => new FatSettings();

	/// <summary>
	/// Creates the VFS mount.
	/// </summary>
	/// <returns></returns>
	public override IFileSystem CreateVFSMount()
	{
		return new VfsFileSystem(this);
	}

	/// <summary>
	/// Gets a value indicating whether this instance is read only.
	/// </summary>
	/// <value>
	/// 	<c>true</c> if this instance is read only; otherwise, <c>false</c>.
	/// </value>
	public bool IsReadOnly => !partition.CanWrite;

	internal object SyncRoot => partition;

	/// <summary>
	/// Gets the cluster size in bytes.
	/// </summary>
	/// <value>
	/// The cluster size in bytes.
	/// </value>
	public uint ClusterSizeInBytes { get; private set; }

	/// <summary>
	/// Gets the sectors per cluster.
	/// </summary>
	/// <value>The sectors per cluster.</value>
	public uint SectorsPerCluster => sectorsPerCluster;

	/// <summary>
	/// Reads the cluster.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <returns></returns>
	public byte[] ReadCluster(uint cluster)
	{
		return ReadBlockChecked(GetSectorByCluster(cluster), sectorsPerCluster);
	}

	/// <summary>
	/// Reads the cluster.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <param name="block">The block.</param>
	/// <returns></returns>
	public bool ReadCluster(uint cluster, byte[] block)
	{
		return partition.ReadBlock(GetSectorByCluster(cluster), sectorsPerCluster, block);
	}

	/// <summary>
	/// Writes the cluster.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <param name="block">The block.</param>
	/// <returns></returns>
	public bool WriteCluster(uint cluster, byte[] block)
	{
		return partition.WriteBlock(GetSectorByCluster(cluster), sectorsPerCluster, block);
	}

	private byte[] ReadBlockChecked(uint sector, uint count)
	{
		if ((ulong)sector + count > partition.BlockCount)
			throw new IOException("FAT block is outside the partition.");
		var data = new byte[count * BlockSize];
		if (!partition.ReadBlock(sector, count, data))
			throw new IOException("Unable to read FAT filesystem block.");
		return data;
	}

	private void WriteBlockChecked(uint sector, uint count, byte[] data)
	{
		if ((ulong)sector + count > partition.BlockCount || !partition.WriteBlock(sector, count, data))
			throw new IOException("Unable to write FAT filesystem block.");
	}

	/// <summary>
	/// Reads the boot sector.
	/// </summary>
	/// <returns></returns>
	protected bool ReadBootSector()
	{
		IsValid = false;

		if (BlockSize != 512)   // only going to work with 512 sector sizes (for now)
			return false;

		var bootSector = new DataBlock(ReadBlockChecked(0, 1));

		if (bootSector.GetUShort(BootSector.BootSectorSignature) != 0xAA55)
			return false;

		byte extendedBootSignature = bootSector.GetByte(BootSector.ExtendedBootSignature);
		byte extendedBootSignature32 = bootSector.GetByte(BootSector.FAT32_ExtendedBootSignature);

		if (extendedBootSignature != 0x29 && extendedBootSignature != 0x28 && extendedBootSignature32 != 0x29)
			return false;

		bytesPerSector = bootSector.GetUShort(BootSector.BytesPerSector);
		if (bytesPerSector != 512)
			return false;

		sectorsPerCluster = bootSector.GetByte(BootSector.SectorsPerCluster);
		if (sectorsPerCluster == 0 || (sectorsPerCluster & (sectorsPerCluster - 1)) != 0)
			return false;

		reservedSectors = bootSector.GetUShort(BootSector.ReservedSectors);
		nbrFats = bootSector.GetByte(BootSector.FatAllocationTables);
		rootEntries = bootSector.GetUShort(BootSector.MaxRootDirEntries);
		rootCluster32 = bootSector.GetUInt32(BootSector.FAT32_ClusterNumberOfRoot);

		uint sectorsPerFat16 = bootSector.GetUShort(BootSector.SectorsPerFAT);
		uint sectorsPerFat32 = bootSector.GetUInt32(BootSector.FAT32_SectorPerFAT);
		uint totalSectors16 = bootSector.GetUShort(BootSector.TotalSectors16);
		uint totalSectors32 = bootSector.GetUInt32(BootSector.TotalSectors32);
		sectorsPerFat = sectorsPerFat16 != 0 ? sectorsPerFat16 : sectorsPerFat32;
		uint fatSectors = 0;

		if (reservedSectors == 0 || nbrFats is 0 or > 2)
			return false;

		fatSectors = nbrFats * sectorsPerFat;
		if (fatSectors < sectorsPerFat)
			return false;

		ClusterSizeInBytes = sectorsPerCluster * BlockSize;
		rootDirSectors = (rootEntries * 32 + (bytesPerSector - 1)) / bytesPerSector;
		totalSectors = totalSectors16 != 0 ? totalSectors16 : totalSectors32;
		if (totalSectors == 0 || totalSectors > partition.BlockCount)
			return false;

		ulong firstDataSectorLong = (ulong)reservedSectors + fatSectors + rootDirSectors;
		if (firstDataSectorLong >= totalSectors)
			return false;

		firstDataSector = (uint)firstDataSectorLong;
		dataSectors = totalSectors - firstDataSector;
		totalClusters = dataSectors / sectorsPerCluster;
		entriesPerSector = bytesPerSector / 32;
		firstRootDirectorySector = reservedSectors + fatSectors;
		dataAreaStart = firstDataSector;

		// Some basic checks
		if (nbrFats is 0 or > 2 || totalSectors == 0 || sectorsPerFat == 0)
			return false;

		if (sectorsPerFat16 == 0 && rootEntries == 0 && rootCluster32 >= 2)
			FATType = FatType.FAT32;
		else if (totalClusters < 4085)
			FATType = FatType.FAT12;
		else if (totalClusters < 65525)
			FATType = FatType.FAT16;
		else
			FATType = FatType.FAT32;

		if (FATType == FatType.FAT12)
		{
			reservedClusterMark = 0xFF0;
			endOfClusterMark = 0x0FF8;
			badClusterMark = 0x0FF7;
			fatMask = 0xFFFFFFFF;
			fatEntries = (uint)((ulong)sectorsPerFat * BlockSize * 2 / 3);
		}
		else if (FATType == FatType.FAT16)
		{
			reservedClusterMark = 0xFFF0;
			endOfClusterMark = 0xFFF8;
			badClusterMark = 0xFFF7;
			fatMask = 0xFFFFFFFF;
			fatEntries = sectorsPerFat * BlockSize / 2;
		}
		else
		{
			reservedClusterMark = 0x0FFFFFF0;
			endOfClusterMark = 0x0FFFFFF8;
			badClusterMark = 0x0FFFFFF7;
			fatMask = 0x0FFFFFFF;
			fatEntries = (uint)Math.Min((ulong)sectorsPerFat * BlockSize / 4, uint.MaxValue);
		}

		// The FAT must contain entries for the entire data area and both reserved entries.
		if ((ulong)totalClusters + 2 > fatEntries)
			return false;

		activeFat = 0;
		mirrorFats = true;
		fsInfoSector = 0;

		if (FATType == FatType.FAT32)
		{
			if ((ulong)totalClusters + 2 > reservedClusterMark || rootCluster32 < 2 || rootCluster32 - 2 >= totalClusters || rootEntries != 0 || sectorsPerFat16 != 0)
				return false;

			var flags = bootSector.GetUShort(BootSector.FAT32_Flags);
			mirrorFats = (flags & 0x80) == 0;
			activeFat = mirrorFats ? 0u : (uint)(flags & 0x0F);
			if (activeFat >= nbrFats)
				return false;

			var infoSector = bootSector.GetUShort(BootSector.FAT32_SectorFSInformation);
			if (infoSector != 0 && infoSector != 0xFFFF)
			{
				if (infoSector >= reservedSectors)
					return false;
				fsInfoSector = infoSector;
			}

			VolumeLabel = bootSector.GetString(BootSector.FAT32_VolumeLabel, 11).TrimEnd();
		}
		else
		{
			if (rootEntries == 0)
				return false;
			VolumeLabel = bootSector.GetString(BootSector.VolumeLabel, 11).TrimEnd();
		}

		SerialNumber = bootSector.GetBytes(FATType != FatType.FAT32 ? BootSector.IDSerialNumber : BootSector.FAT32_IDSerialNumber, 4);

		IsValid = true;

		return IsValid;
	}

	/// <summary>
	/// Formats the partition with specified fat settings.
	/// </summary>
	/// <param name="fatSettings">The fat settings.</param>
	/// <returns>True if the format succeeds; false if the layout or resulting filesystem is invalid.</returns>
	/// <remarks>Invalid layouts are rejected before writing to the partition.</remarks>
	public bool Format(FatSettings fatSettings)
	{
		lock (SyncRoot)
			return FormatCore(fatSettings);
	}

	/// <summary>
	/// Computes the geometry used to format a 512-byte-sector partition.
	/// </summary>
	/// <remarks>The cluster count includes the FAT32 root directory cluster; FAT32 uses two FATs and 32 reserved sectors.
	/// A false result means this formatter cannot create the requested FAT type at that size.</remarks>
	public static bool TryGetFormatGeometry(FatType type, uint sectorCount, out byte sectorsPerCluster, out uint sectorsPerFat, out uint clusterCount)
	{
		sectorsPerCluster = GetSectorsPerClusterByTotalSectors(type, sectorCount);
		sectorsPerFat = 0;
		clusterCount = 0;
		const uint sectorSize = 512;
		const byte fatCount = 2;

		if (sectorsPerCluster == 0)
			return false;

		uint reserved = type == FatType.FAT32 ? 32u : 1u;
		uint roots = type == FatType.FAT32 ? 0u : 512u;
		var rootSectors = (roots * 32 + (sectorSize - 1)) / sectorSize;
		if (sectorCount <= reserved + rootSectors)
			return false;

		uint val1 = sectorCount - (reserved + rootSectors);
		uint val2 = (uint)(sectorsPerCluster * 256 + fatCount);

		if (type == FatType.FAT32)
			val2 /= 2;

		sectorsPerFat = (uint)(((ulong)val1 + val2 - 1) / val2);
		var firstData = (ulong)reserved + (ulong)fatCount * sectorsPerFat + rootSectors;
		if (firstData >= sectorCount || (type != FatType.FAT32 && sectorsPerFat > ushort.MaxValue))
			return false;

		clusterCount = (uint)((sectorCount - firstData) / sectorsPerCluster);
		var classifiedType = clusterCount < 4085 ? FatType.FAT12 : clusterCount < 65525 ? FatType.FAT16 : FatType.FAT32;
		var fatCapacity = (ulong)sectorsPerFat * sectorSize * 8 / (byte)type;
		return type == classifiedType && (ulong)clusterCount + 2 <= fatCapacity
			&& (type != FatType.FAT32 || (ulong)clusterCount + 2 <= 0x0FFFFFF0);
	}

	private bool FormatCore(FatSettings fatSettings)
	{
		if (!partition.CanWrite || BlockSize != 512 || partition.BlockCount > uint.MaxValue)
			return false;

		var type = fatSettings.FATType;
		var sectorCount = (uint)partition.BlockCount;
		if (!TryGetFormatGeometry(type, sectorCount, out var clusterSectors, out var sectorsPerFat, out var clusterCount))
			return false;

		const uint sectorSize = 512;
		const byte fatCount = 2;
		uint reserved = type == FatType.FAT32 ? 32u : 1u;
		uint roots = type == FatType.FAT32 ? 0u : 512u;
		var rootSectors = (roots * 32 + (sectorSize - 1)) / sectorSize;
		var firstData = (ulong)reserved + (ulong)fatCount * sectorsPerFat + rootSectors;

		IsValid = false;
		FATType = type;
		bytesPerSector = sectorSize;
		nbrFats = fatCount;
		totalSectors = sectorCount;
		sectorsPerCluster = clusterSectors;
		reservedSectors = reserved;
		rootEntries = roots;
		rootDirSectors = rootSectors;
		firstRootDirectorySector = reserved + fatCount * sectorsPerFat;
		firstDataSector = (uint)firstData;
		dataAreaStart = firstDataSector;
		dataSectors = totalSectors - firstDataSector;
		totalClusters = clusterCount;

		var bootSector = new DataBlock(512);

		bootSector.SetUInt32(BootSector.JumpInstruction, 0);
		bootSector.SetString(BootSector.EOMName, "MOSA    ");
		bootSector.SetUShort(BootSector.BytesPerSector, (ushort)bytesPerSector);
		bootSector.SetByte(BootSector.SectorsPerCluster, sectorsPerCluster);
		bootSector.SetUShort(BootSector.ReservedSectors, (ushort)reservedSectors);
		bootSector.SetByte(BootSector.FatAllocationTables, nbrFats);
		bootSector.SetUShort(BootSector.MaxRootDirEntries, (ushort)rootEntries);
		bootSector.SetUShort(BootSector.BootSectorSignature, 0xAA55);

		if (totalSectors > 0xFFFF)
		{
			bootSector.SetUShort(BootSector.TotalSectors16, 0);
			bootSector.SetUInt32(BootSector.TotalSectors32, totalSectors);
		}
		else
		{
			bootSector.SetUShort(BootSector.TotalSectors16, (ushort)totalSectors);
			bootSector.SetUInt32(BootSector.TotalSectors32, 0);
		}

		if (fatSettings.FloppyMedia)
		{
			// Default is 1.44
			bootSector.SetByte(BootSector.MediaDescriptor, 0xF0); // 0xF0 = 3.5" Double Sided, 80 tracks per side, 18 sectors per track (1.44MB).
		}
		else
		{
			bootSector.SetByte(BootSector.MediaDescriptor, 0xF8); // 0xF8 = Hard disk
		}

		bootSector.SetUShort(BootSector.SectorsPerTrack, fatSettings.SectorsPerTrack);
		bootSector.SetUShort(BootSector.NumberOfHeads, fatSettings.NumberOfHeads);
		bootSector.SetUInt32(BootSector.HiddenSectors, fatSettings.HiddenSectors);

		if (FATType != FatType.FAT32)
		{
			bootSector.SetUShort(BootSector.SectorsPerFAT, (ushort)sectorsPerFat);
			if (fatSettings.FloppyMedia)
				bootSector.SetByte(BootSector.PhysicalDriveNbr, 0x00);
			else
				bootSector.SetByte(BootSector.PhysicalDriveNbr, 0x80);

			bootSector.SetByte(BootSector.ReservedCurrentHead, 0);
			bootSector.SetByte(BootSector.ExtendedBootSignature, 0x29);
			bootSector.SetBytes(BootSector.IDSerialNumber, fatSettings.SerialID, 0, (uint)Math.Min(4, fatSettings.SerialID.Length));

			if (string.IsNullOrEmpty(fatSettings.VolumeLabel))
			{
				bootSector.SetString(BootSector.VolumeLabel, "NO NAME    ");
			}
			else
			{
				bootSector.SetString(BootSector.VolumeLabel, "           ");  // 11 blank spaces
				bootSector.SetString(BootSector.VolumeLabel, fatSettings.VolumeLabel, (uint)Math.Min(11, fatSettings.VolumeLabel.Length));
			}

			if (fatSettings.OSBootCode != null)
			{
				bootSector.SetBytes(BootSector.JumpInstruction, fatSettings.OSBootCode, BootSector.JumpInstruction, 3);
				bootSector.SetBytes(BootSector.OSBootCode, fatSettings.OSBootCode, BootSector.OSBootCode, (uint)Math.Min(448, fatSettings.OSBootCode.Length));
			}

			if (FATType == FatType.FAT12)
				bootSector.SetString(BootSector.FATType, "FAT12   ");
			else
				bootSector.SetString(BootSector.FATType, "FAT16   ");
		}

		if (FATType == FatType.FAT32)
		{
			bootSector.SetUShort(BootSector.SectorsPerFAT, 0);
			bootSector.SetUInt32(BootSector.FAT32_SectorPerFAT, sectorsPerFat);
			bootSector.SetByte(BootSector.FAT32_Flags, 0);
			bootSector.SetUShort(BootSector.FAT32_Version, 0);
			bootSector.SetUInt32(BootSector.FAT32_ClusterNumberOfRoot, 2);
			bootSector.SetUShort(BootSector.FAT32_SectorFSInformation, 1);
			bootSector.SetUShort(BootSector.FAT32_SecondBootSector, 6);
			bootSector.SetByte(BootSector.FAT32_PhysicalDriveNbr, 0x80);
			bootSector.SetByte(BootSector.FAT32_Reserved2, 0);
			bootSector.SetByte(BootSector.FAT32_ExtendedBootSignature, 0x29);
			bootSector.SetBytes(BootSector.FAT32_IDSerialNumber, fatSettings.SerialID, 0, (uint)Math.Min(4, fatSettings.SerialID.Length));
			if (string.IsNullOrEmpty(fatSettings.VolumeLabel))
			{
				bootSector.SetString(BootSector.FAT32_VolumeLabel, "NO NAME    ");
			}
			else
			{
				bootSector.SetString(BootSector.FAT32_VolumeLabel, "           ");
				bootSector.SetString(BootSector.FAT32_VolumeLabel, fatSettings.VolumeLabel, (uint)Math.Min(11, fatSettings.VolumeLabel.Length));
			}
			bootSector.SetString(BootSector.FAT32_FATType, "FAT32   ");

			if (fatSettings.OSBootCode != null && fatSettings.OSBootCode.Length == 512)
			{
				bootSector.SetBytes(BootSector.JumpInstruction, fatSettings.OSBootCode, BootSector.JumpInstruction, 3);
				bootSector.SetBytes(BootSector.FAT32_OSBootCode, fatSettings.OSBootCode, BootSector.FAT32_OSBootCode, 420);
			}
			else
			{
				bootSector.SetByte(BootSector.JumpInstruction, 0xEB);  // 0xEB = JMP Instruction
				bootSector.SetByte(BootSector.JumpInstruction + 1, 0x58);
				bootSector.SetByte(BootSector.JumpInstruction + 2, 0x90);
				if (fatSettings.OSBootCode != null)
					bootSector.SetBytes(BootSector.FAT32_OSBootCode, fatSettings.OSBootCode, 0, (uint)Math.Min(420, fatSettings.OSBootCode.Length));
			}
		}

		// Write Boot Sector
		WriteBlockChecked(0, 1, bootSector.Data);

		if (FATType == FatType.FAT32)
		{
			// Write backup Boot Sector
			WriteBlockChecked(6, 1, bootSector.Data);

			// Create FSInfo Structure
			var infoSector = new DataBlock(512);

			infoSector.SetUInt32(FSInfo.FSI_LeadSignature, 0x41615252);

			//FSInfo.FSI_Reserved1
			infoSector.SetUInt32(FSInfo.FSI_StructureSigature, 0x61417272);
			infoSector.SetUInt32(FSInfo.FSI_FreeCount, 0xFFFFFFFF);
			infoSector.SetUInt32(FSInfo.FSI_NextFree, 0xFFFFFFFF);

			//FSInfo.FSI_Reserved2
			infoSector.SetUInt32(FSInfo.FSI_TrailSignature, 0xAA550000);

			// Write FSInfo Structure
			WriteBlockChecked(1, 1, infoSector.Data);
			WriteBlockChecked(7, 1, infoSector.Data);

			// Create 2nd sector
			var secondSector = new DataBlock(512);

			secondSector.SetUShort(FSInfo.FSI_TrailSignature2, 0xAA55);

			WriteBlockChecked(2, 1, secondSector.Data);
			WriteBlockChecked(8, 1, secondSector.Data);
		}

		// Create FAT table(s)

		// Clear primary & secondary FATs
		var emptyFat = new DataBlock(512);

		for (uint i = 1; i < sectorsPerFat; i++)
			WriteBlockChecked(reservedSectors + i, 1, emptyFat.Data);

		if (nbrFats == 2)
		{
			for (uint i = 1; i < sectorsPerFat; i++)
			{
				WriteBlockChecked(reservedSectors + sectorsPerFat + i, 1, emptyFat.Data);
			}
		}

		// First FAT block is special
		var firstFat = new DataBlock(512);

		if (FATType == FatType.FAT12)
		{
			firstFat.SetByte(1, 0xFF);
			firstFat.SetByte(2, 0xFF); // 0xF8
		}
		else if (FATType == FatType.FAT16)
		{
			firstFat.SetUShort(0, 0xFFFF);
			firstFat.SetUShort(2, 0xFFFF); // 0xFFF8
		}
		else // if (type == FatType.FAT32)
		{
			firstFat.SetUInt32(0, 0x0FFFFFFF);
			firstFat.SetUInt32(4, 0x0FFFFFFF); // 0x0FFFFFF8
			firstFat.SetUInt32(8, 0x0FFFFFFF); // Also reserve the 2nd cluster for root directory
		}

		if (fatSettings.FloppyMedia)
			firstFat.SetByte(0, 0xF0);
		else
			firstFat.SetByte(0, 0xF8);

		WriteBlockChecked(reservedSectors, 1, firstFat.Data);

		if (nbrFats == 2)
			WriteBlockChecked(reservedSectors + sectorsPerFat, 1, firstFat.Data);

		// Create Empty Root Directory
		if (FATType == FatType.FAT32)
		{
			uint rootSector = dataAreaStart;
			var rootBlock = new DataBlock(512);
			if (!string.IsNullOrEmpty(fatSettings.VolumeLabel))
			{
				rootBlock.SetBytes(Entry.DOSName, bootSector.Data, BootSector.FAT32_VolumeLabel, 11);
				rootBlock.SetByte(Entry.FileAttributes, (byte)FatFileAttributes.VolumeLabel);
			}
			WriteBlockChecked(rootSector, 1, rootBlock.Data);
			for (uint i = 1; i < sectorsPerCluster; i++)
				WriteBlockChecked(rootSector + i, 1, emptyFat.Data);
		}
		else
		{
			for (uint i = 0; i < rootDirSectors; i++)
				WriteBlockChecked(firstRootDirectorySector + i, 1, emptyFat.Data);
		}

		return ReadBootSector();
	}

	/// <summary>
	/// Determines whether [is cluster free] [the specified cluster].
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <returns>
	/// 	<c>true</c> if [is cluster free] [the specified cluster]; otherwise, <c>false</c>.
	/// </returns>
	protected bool IsClusterFree(uint cluster)
	{
		return (cluster & fatMask) == 0x00;
	}

	/// <summary>
	/// Determines whether [is cluster reserved] [the specified cluster].
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <returns>
	/// 	<c>true</c> if [is cluster reserved] [the specified cluster]; otherwise, <c>false</c>.
	/// </returns>
	protected bool IsClusterReserved(uint cluster)
	{
		return (cluster & fatMask) == 0x00 || ((cluster & fatMask) >= reservedClusterMark && (cluster & fatMask) < badClusterMark);
	}

	/// <summary>
	/// Determines whether [is cluster bad] [the specified cluster].
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <returns>
	/// 	<c>true</c> if [is cluster bad] [the specified cluster]; otherwise, <c>false</c>.
	/// </returns>
	protected bool IsClusterBad(uint cluster)
	{
		return (cluster & fatMask) == badClusterMark;
	}

	/// <summary>
	/// Determines whether [is cluster last] [the specified cluster].
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <returns>
	/// 	<c>true</c> if [is cluster last] [the specified cluster]; otherwise, <c>false</c>.
	/// </returns>
	protected bool IsClusterLast(uint cluster)
	{
		return (cluster & fatMask) >= endOfClusterMark;
	}

	/// <summary>
	/// Gets the cluster by sector.
	/// </summary>
	/// <param name="sector">The sector.</param>
	/// <returns></returns>
	protected uint GetClusterBySector(uint sector)
	{
		if (sector < dataAreaStart)
			return 0;

		return (sector - dataAreaStart) / sectorsPerCluster;
	}

	/// <summary>
	/// Gets the sector by cluster.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <returns></returns>
	public uint GetSectorByCluster(uint cluster)
	{
		if (cluster < 2 || cluster - 2 >= totalClusters)
			throw new InvalidOperationException("FAT cluster is outside the data area.");
		return dataAreaStart + (cluster - 2) * sectorsPerCluster;
	}

	/// <summary>
	/// Gets the cluster entry value.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <returns></returns>
	protected uint GetClusterEntryValue(uint cluster)
	{
		if (cluster < 2 || cluster - 2 >= totalClusters || cluster >= fatEntries)
			throw new InvalidOperationException("FAT cluster is outside the data area.");
		uint fatoffset = 0;

		if (FATType == FatType.FAT12)
			fatoffset = cluster + cluster / 2;
		else if (FATType == FatType.FAT16)
			fatoffset = cluster * 2;
		else //if (type == FatType.FAT32)
			fatoffset = cluster * 4;

		uint sector = reservedSectors + activeFat * sectorsPerFat + fatoffset / bytesPerSector;
		uint sectorOffset = fatoffset % bytesPerSector;
		uint nbrSectors = 1;

		if (FATType == FatType.FAT12 && sectorOffset == bytesPerSector - 1)
			nbrSectors = 2;

		var fat = new DataBlock(ReadBlockChecked(sector, nbrSectors));

		uint clusterValue;

		if (FATType == FatType.FAT12)
		{
			clusterValue = fat.GetUShort(sectorOffset);
			if (cluster % 2 == 1)
				clusterValue >>= 4;
			else
				clusterValue &= 0x0FFF;
		}
		else if (FATType == FatType.FAT16)
		{
			clusterValue = fat.GetUShort(sectorOffset);
		}
		else //if (type == FatType.FAT32)
		{
			clusterValue = fat.GetUInt32(sectorOffset) & 0x0FFFFFFF;
		}

		return clusterValue;
	}

	/// <summary>
	/// Sets the cluster entry value.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	/// <param name="nextcluster">The next cluster.</param>
	/// <returns></returns>
	protected bool SetClusterEntryValue(uint cluster, uint nextcluster)
	{
		if (cluster < 2 || cluster - 2 >= totalClusters || cluster >= fatEntries)
			throw new InvalidOperationException("FAT cluster is outside the data area.");
		uint fatOffset = 0;

		if (FATType == FatType.FAT12)
			fatOffset = cluster + cluster / 2;
		else if (FATType == FatType.FAT16)
			fatOffset = cluster * 2;
		else //if (type == FatType.FAT32)
			fatOffset = cluster * 4;

		uint sector = reservedSectors + fatOffset / bytesPerSector;
		uint sectorOffset = fatOffset % bytesPerSector;
		uint nbrSectors = 1;

		if (FATType == FatType.FAT12 && sectorOffset == bytesPerSector - 1)
			nbrSectors = 2;

		var firstFat = mirrorFats ? 0u : activeFat;
		var fatCount = mirrorFats ? nbrFats : 1u;
		sector += firstFat * sectorsPerFat;
		var original = new byte[fatCount][];
		for (var index = 0u; index < fatCount; index++)
			original[index] = ReadBlockChecked(sector + index * sectorsPerFat, nbrSectors);
		var data = new byte[original[0].Length];
		Array.Copy(original[0], 0, data, 0, data.Length);
		var fat = new DataBlock(data);

		switch (FATType)
		{
			case FatType.FAT12:
				{
					uint clustervalue = fat.GetUShort(sectorOffset);

					if (cluster % 2 == 1)
						clustervalue = (clustervalue & 0x000F) | (nextcluster << 4);
					else
						clustervalue = (clustervalue & 0xF000) | (nextcluster & 0x0FFF);

					fat.SetUShort(sectorOffset, (ushort)clustervalue);
					break;
				}
			case FatType.FAT16:
				{
					fat.SetUShort(sectorOffset, (ushort)(nextcluster & 0xFFFF));
					break;
				}
			default:
				{
					uint existing = fat.GetUInt32(sectorOffset);
					fat.SetUInt32(sectorOffset, (existing & 0xF0000000u) | (nextcluster & fatMask));
					break;
				}
		}

		byte[] updatedInfo = null;
		if (FATType == FatType.FAT32 && fsInfoSector != 0)
		{
			var oldValue = new DataBlock(original[0]).GetUInt32(sectorOffset) & fatMask;
			var newValue = nextcluster & fatMask;
			if ((oldValue == 0) != (newValue == 0))
				updatedInfo = PrepareFsInfoUpdate(cluster, newValue == 0);
		}

		for (var index = 0u; index < fatCount; index++)
		{
			if (!partition.WriteBlock(sector + index * sectorsPerFat, nbrSectors, fat.Data))
			{
				for (var rollback = 0u; rollback < index; rollback++)
				{
					if (!partition.WriteBlock(sector + rollback * sectorsPerFat, nbrSectors, original[rollback]))
						throw new IOException("Unable to restore FAT mirror after a write failure.");
				}
				return false;
			}
		}

		if (updatedInfo != null && !partition.WriteBlock(fsInfoSector, 1, updatedInfo))
		{
			for (var rollback = 0u; rollback < fatCount; rollback++)
			{
				if (!partition.WriteBlock(sector + rollback * sectorsPerFat, nbrSectors, original[rollback]))
					throw new IOException("Unable to restore FAT after an FSInfo write failure.");
			}
			throw new IOException("Unable to update FAT32 FSInfo.");
		}

		return true;
	}

	private byte[] PrepareFsInfoUpdate(uint cluster, bool freed)
	{
		var info = new DataBlock(ReadBlockChecked(fsInfoSector, 1));
		if (info.GetUInt32(FSInfo.FSI_LeadSignature) != 0x41615252
			|| info.GetUInt32(FSInfo.FSI_StructureSigature) != 0x61417272
			|| info.GetUInt32(FSInfo.FSI_TrailSignature) != 0xAA550000)
			return null;

		var freeCount = info.GetUInt32(FSInfo.FSI_FreeCount);
		var nextFree = info.GetUInt32(FSInfo.FSI_NextFree);
		if (!freed && freeCount == uint.MaxValue && nextFree == uint.MaxValue)
			return null;

		if (freeCount > totalClusters || (freed && freeCount == totalClusters) || (!freed && freeCount == 0))
			freeCount = uint.MaxValue;
		else
			freeCount = freed ? freeCount + 1 : freeCount - 1;

		if (freed)
			nextFree = cluster;
		else if (nextFree == cluster || (nextFree != uint.MaxValue && (nextFree < 2 || nextFree - 2 >= totalClusters)))
			nextFree = uint.MaxValue;

		info.SetUInt32(FSInfo.FSI_FreeCount, freeCount);
		info.SetUInt32(FSInfo.FSI_NextFree, nextFree);
		var updated = info.Data;

		// An interrupted FAT update must not leave a trusted stale free count.
		var pending = new byte[updated.Length];
		Array.Copy(updated, 0, pending, 0, updated.Length);
		var pendingInfo = new DataBlock(pending);
		pendingInfo.SetUInt32(FSInfo.FSI_FreeCount, uint.MaxValue);
		pendingInfo.SetUInt32(FSInfo.FSI_NextFree, uint.MaxValue);
		WriteBlockChecked(fsInfoSector, 1, pending);
		return updated;
	}

	/// <summary>
	/// Gets the sectors per cluster by total sectors.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="sectors">The sectors.</param>
	/// <returns></returns>
	public static byte GetSectorsPerClusterByTotalSectors(FatType type, uint sectors)
	{
		switch (type)
		{
			case FatType.FAT12:
				{
					if (sectors < 512) return 1;
					else if (sectors == 720) return 2;
					else if (sectors == 1440) return 2;
					else if (sectors <= 2880) return 1;
					else if (sectors <= 5760) return 2;
					else if (sectors <= 16384) return 4;
					else if (sectors <= 32768) return 8;
					else return 0;
				}
			case FatType.FAT16:
				{
					if (sectors < 8400) return 0;
					else if (sectors < 32680) return 2;
					else if (sectors < 262144) return 4;
					else if (sectors < 524288) return 8;
					else if (sectors < 1048576) return 16;
					else if (sectors < 2097152) return 32;
					else if (sectors < 4194304) return 64;
					else return 0;
				}
			case FatType.FAT32:
				{
					if (sectors < 66600) return 0;
					else if (sectors < 532480) return 1;
					else if (sectors < 16777216) return 8;
					else if (sectors < 33554432) return 16;
					else if (sectors < 67108864) return 32;
					else return 64;
				}
			default: return 0;
		}
	}

	/// <summary>
	/// Extracts the name of the file.
	/// </summary>
	/// <param name="directory">The directory.</param>
	/// <param name="index">The index.</param>
	/// <returns></returns>
	internal static string ExtractFileName(byte[] directory, uint index)
	{
		var baseName = new char[8];
		var extension = new char[3];

		for (uint i = 0; i < 8; i++)
			baseName[i] = (char)directory[index + i + Entry.DOSName];
		for (uint i = 0; i < 3; i++)
			extension[i] = (char)directory[index + i + Entry.DOSExtension];

		if (baseName[0] == (char)FileNameAttribute.Escape)
			baseName[0] = (char)FileNameAttribute.Deleted;

		var baseLength = 8;
		while (baseLength > 0 && baseName[baseLength - 1] == ' ')
			baseLength--;

		var extensionLength = 3;
		while (extensionLength > 0 && extension[extensionLength - 1] == ' ')
			extensionLength--;

		var name = new string(baseName, 0, baseLength);
		if (extensionLength != 0)
			name += '.' + new string(extension, 0, extensionLength);

		return name;
	}

	/// <summary>
	/// Determines whether [is valid fat character] [the specified c].
	/// </summary>
	/// <param name="c">The c.</param>
	/// <returns>
	/// 	<c>true</c> if [is valid fat character] [the specified c]; otherwise, <c>false</c>.
	/// </returns>
	protected static bool IsValidFatCharacter(char c)
	{
		if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
			return true;

		//if (c >= 128 || c >= 255)
		//return false;

		const string valid = " !#$%&'()-@^_`{}~";

		for (int i = 0; i < valid.Length; i++)
		{
			if (valid[i] == c)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Gets the cluster entry.
	/// </summary>
	/// <param name="data">The data.</param>
	/// <param name="index">The index.</param>
	/// <param name="type">The type.</param>
	/// <returns></returns>
	internal static uint GetClusterEntry(byte[] data, uint index, FatType type)
	{
		var entry = new DataBlock(data);

		uint cluster = entry.GetUShort(Entry.FirstCluster + index * Entry.EntrySize);

		if (type == FatType.FAT32)
			cluster |= (uint)entry.GetUShort(Entry.EAIndex + index * Entry.EntrySize) << 16;

		return cluster;
	}

	public FatFileLocation FindEntry(string name)
	{
		return FindEntryByName(name, 0);
	}

	internal FatFileLocation FindEntryByName(string name, uint startCluster)
	{
		lock (SyncRoot)
			return FindEntryByNameCore(name, startCluster);
	}

	private FatFileLocation FindEntryByNameCore(string name, uint startCluster)
	{
		if (string.IsNullOrEmpty(name))
			return new FatFileLocation();
		var shortName = IsShortFileName(name) ? name.ToUpper() : GetShortFileName(name);
		return FindEntry(startCluster, (data, offset) =>
		{
			byte first = data[(int)(offset + Entry.DOSName)];
			var attributes = (FatFileAttributes)data[(int)(offset + Entry.FileAttributes)];
			if (first == FileNameAttribute.LastEntry || first == FileNameAttribute.Deleted || first == FileNameAttribute.Dot
				|| (attributes & FatFileAttributes.VolumeLabel) != 0)
				return false;
			for (var index = 0; index < 11; index++)
				if (char.ToUpper((char)data[offset + (uint)index]) != shortName[index])
					return false;
			return true;
		});
	}

	internal FatFileLocation FindEntryByCluster(uint cluster, uint startCluster)
	{
		lock (SyncRoot)
			return FindEntryByClusterCore(cluster, startCluster);
	}

	internal FatFileLocation FindEntryByClusterCore(uint cluster, uint startCluster)
	{
		return FindEntry(startCluster, (data, offset) =>
		{
			byte first = data[(int)(offset + Entry.DOSName)];
			if (first == 0x00 || first == 0xE5 || first == 0x2E || first == 0x05)
				return false;
			return GetClusterEntry(data, offset / Entry.EntrySize, FATType) == cluster;
		});
	}

	internal FatFileLocation FindEmptyEntry(uint startCluster)
	{
		var location = FindEntry(startCluster, (data, offset) =>
		{
			byte first = data[(int)(offset + Entry.DOSName)];
			return first == 0x00 || first == 0xE5;
		});
		if (location.IsValid || (startCluster == 0 && FATType != FatType.FAT32))
			return location;

		var cluster = startCluster == 0 ? rootCluster32 : startCluster;
		var visited = new List<uint>();
		while (true)
		{
			if (cluster < 2 || cluster - 2 >= totalClusters || visited.Contains(cluster))
				throw new InvalidOperationException("Invalid FAT directory chain.");
			visited.Add(cluster);
			var next = GetClusterEntryValue(cluster);
			if (IsClusterLast(next))
				break;
			if (IsClusterFree(next) || IsClusterBad(next) || IsClusterReserved(next))
				throw new InvalidOperationException("Invalid FAT directory chain.");
			cluster = next;
		}

		var added = AllocateCluster();
		if (added == 0)
			throw new IOException("No free cluster for FAT directory.");
		var linked = false;
		try
		{
			var sector = GetSectorByCluster(added);
			var empty = new byte[bytesPerSector];
			for (var index = 0u; index < sectorsPerCluster; index++)
				WriteBlockChecked(sector + index, 1, empty);
			if (!SetClusterEntryValue(cluster, added))
				throw new IOException("Unable to extend FAT directory.");
			linked = true;
			return new FatFileLocation(0, sector, 0, false);
		}
		finally
		{
			if (!linked && !FreeClusterChain(added))
				throw new IOException("Unable to release failed FAT directory allocation.");
		}
	}

	internal FatFileLocation FindVolumeEntry(uint startCluster)
	{
		return FindEntry(startCluster, (data, offset) =>
		{
			byte first = data[(int)(offset + Entry.DOSName)];
			if (first == 0x00 || first == 0xE5 || first == 0x2E || first == 0x05)
				return false;
			var attributes = (FatFileAttributes)data[(int)(offset + Entry.FileAttributes)];
			return (attributes & FatFileAttributes.VolumeLabel) != 0;
		});
	}

	private FatFileLocation FindEntry(uint startCluster, Func<byte[], uint, bool> match)
	{
		var fixedRoot = startCluster == 0 && FATType != FatType.FAT32;
		var cluster = startCluster == 0 ? rootCluster32 : startCluster;
		var sector = fixedRoot ? firstRootDirectorySector : GetSectorByCluster(cluster);
		var sectorCount = fixedRoot ? rootDirSectors : sectorsPerCluster;

		var visited = new List<uint>();
		while (true)
		{
			for (var offset = 0u; offset < sectorCount; offset++)
			{
				var directory = new DataBlock(ReadBlockChecked(sector + offset, 1));
				for (uint index = 0; index < entriesPerSector; index++)
				{
					if (match(directory.Data, index * 32))
					{
						var attribute = (FatFileAttributes)directory.GetByte(index * Entry.EntrySize + Entry.FileAttributes);
						return new FatFileLocation(GetClusterEntry(directory.Data, index, FATType), sector + offset, index, (attribute & FatFileAttributes.SubDirectory) != 0);
					}

					if (directory.GetByte(Entry.DOSName + index * Entry.EntrySize) == FileNameAttribute.LastEntry)
						return new FatFileLocation();
				}
			}

			if (fixedRoot)
				return new FatFileLocation();
			var nextCluster = GetClusterEntryValue(cluster);
			if (IsClusterLast(nextCluster) || IsClusterBad(nextCluster) || IsClusterFree(nextCluster) || IsClusterReserved(nextCluster))
				return new FatFileLocation();
			if (nextCluster >= endOfClusterMark || nextCluster < 2 || nextCluster - 2 >= totalClusters || visited.Contains(nextCluster))
				return new FatFileLocation();
			visited.Add(nextCluster);
			cluster = nextCluster;
			sector = GetSectorByCluster(cluster);
		}
	}

	/// <summary>
	/// Gets the size of the file.
	/// </summary>
	/// <param name="directoryBlock">The directory block.</param>
	/// <param name="index">The index.</param>
	/// <returns></returns>
	public uint GetFileSize(uint directoryBlock, uint index)
	{
		lock (SyncRoot)
			return GetFileSizeCore(directoryBlock, index);
	}

	internal uint GetFileSizeCore(uint directoryBlock, uint index)
	{
		var directory = new DataBlock(ReadBlockChecked(directoryBlock, 1));
		return directory.GetUInt32(index * Entry.EntrySize + Entry.FileSize);
	}

	internal uint GetFileFirstCluster(uint directoryBlock, uint index)
	{
		lock (SyncRoot)
			return GetFileFirstClusterCore(directoryBlock, index);
	}

	internal uint GetFileFirstClusterCore(uint directoryBlock, uint index)
	{
		var directory = ReadBlockChecked(directoryBlock, 1);
		return GetClusterEntry(directory, index, FATType);
	}

	internal void EnsureFileClusters(uint firstCluster, uint directorySector, uint directorySectorIndex, uint size)
	{
		var requiredClusters = (uint)(((ulong)size + ClusterSizeInBytes - 1) / ClusterSizeInBytes);
		ResizeClusterChain(firstCluster, directorySector, directorySectorIndex, requiredClusters);
	}

	/// <summary>
	/// Updates the length.
	/// </summary>
	/// <param name="size">The size.</param>
	/// <param name="firstCluster">The first cluster.</param>
	/// <param name="directorySector">The directory sector.</param>
	/// <param name="directorySectorIndex">Index of the directory sector.</param>
	public void UpdateLength(uint size, uint firstCluster, uint directorySector, uint directorySectorIndex)
	{
		lock (SyncRoot)
			UpdateLengthCore(size, firstCluster, directorySector, directorySectorIndex);
	}

	internal void UpdateLengthCore(uint size, uint firstCluster, uint directorySector, uint directorySectorIndex)
	{
		var entry = new DataBlock(ReadBlockChecked(directorySector, 1));
		var oldSize = entry.GetUInt32(Entry.FileSize + directorySectorIndex * Entry.EntrySize);
		uint requiredClusters = (uint)(((ulong)size + ClusterSizeInBytes - 1) / ClusterSizeInBytes);
		if (size > oldSize)
			ResizeClusterChain(firstCluster, directorySector, directorySectorIndex, requiredClusters);

		entry = new DataBlock(ReadBlockChecked(directorySector, 1));
		entry.SetUInt32(Entry.FileSize + directorySectorIndex * Entry.EntrySize, size);
		if (size == 0)
		{
			entry.SetUShort(Entry.FirstCluster + directorySectorIndex * Entry.EntrySize, 0);
			entry.SetUShort(Entry.EAIndex + directorySectorIndex * Entry.EntrySize, 0);
		}
		WriteBlockChecked(directorySector, 1, entry.Data);
		if (size == 0 && !FreeClusterChain(firstCluster))
			throw new IOException("Unable to free FAT cluster chain.");
		if (size != 0 && size < oldSize)
			ResizeClusterChain(firstCluster, directorySector, directorySectorIndex, requiredClusters);
	}

	/// <summary>
	/// Creates the file.
	/// </summary>
	/// <param name="filename">The filename.</param>
	/// <param name="fileAttributes">The file attributes.</param>
	/// <returns></returns>
	public FatFileLocation CreateFile(string filename, FatFileAttributes fileAttributes)
	{
		return CreateFile(filename, fileAttributes, 0);
	}

	/// <summary>
	/// Creates the file.
	/// </summary>
	/// <param name="filename">The filename.</param>
	/// <param name="fileAttributes">The file attributes.</param>
	/// <param name="directoryCluster">The directory cluster.</param>
	/// <returns>The created file location, or an invalid location if no directory entry is available.</returns>
	/// <remarks>An existing file with the same short name is truncated; an existing directory causes an exception.</remarks>
	public FatFileLocation CreateFile(string filename, FatFileAttributes fileAttributes, uint directoryCluster)
	{
		lock (SyncRoot)
			return CreateFileCore(filename, fileAttributes, directoryCluster);
	}

	private FatFileLocation CreateFileCore(string filename, FatFileAttributes fileAttributes, uint directoryCluster)
	{
		if (string.IsNullOrEmpty(filename))
			return new FatFileLocation();

		if (!IsShortFileName(filename))
			filename = GetShortFileName(filename);
		var location = FindEntryByNameCore(filename, directoryCluster);

		if (location.IsValid)
		{
			if (location.IsDirectory)
				throw new InvalidOperationException("A directory already uses this FAT name.");
			// Truncate the file
			var entry = new DataBlock(ReadBlockChecked(location.DirectorySector, 1));

			// Truncate the file length and reset the start cluster
			entry.SetUInt32(Entry.FileSize + location.DirectorySectorIndex * Entry.EntrySize, 0);
			entry.SetUInt32(Entry.FirstCluster + location.DirectorySectorIndex * Entry.EntrySize, 0);
			entry.SetUShort(Entry.EAIndex + location.DirectorySectorIndex * Entry.EntrySize, 0);

			WriteBlockChecked(location.DirectorySector, 1, entry.Data);

			if (!FreeClusterChain(location.FirstCluster))
				throw new IOException("Unable to free FAT cluster chain.");

			location.FirstCluster = 0;

			return location;
		}

		// Find an empty location in the directory
		location = FindEmptyEntry(directoryCluster);

		if (!location.IsValid)
			return location;

		var directory = new DataBlock(ReadBlockChecked(location.DirectorySector, 1));

		// Create Entry
		directory.SetString(Entry.DOSName + location.DirectorySectorIndex * Entry.EntrySize, "            ", 11);
		SetShortFileName(directory, location.DirectorySectorIndex * Entry.EntrySize, filename);
		directory.SetByte(Entry.FileAttributes + location.DirectorySectorIndex * Entry.EntrySize, (byte)fileAttributes);
		directory.SetByte(Entry.Reserved + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetByte(Entry.CreationTimeFine + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.CreationTime + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.CreationDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastAccessDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastModifiedTime + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastModifiedDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.FirstCluster + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.EAIndex + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUInt32(Entry.FileSize + location.DirectorySectorIndex * Entry.EntrySize, 0);

		WriteBlockChecked(location.DirectorySector, 1, directory.Data);
		location.FirstCluster = 0;
		location.IsDirectory = false;

		return location;
	}

	public FatFileLocation CreateDirectory(string name, uint directoryCluster)
	{
		lock (SyncRoot)
			return CreateDirectoryCore(name, directoryCluster);
	}

	private FatFileLocation CreateDirectoryCore(string name, uint directoryCluster)
	{
		if (string.IsNullOrEmpty(name))
			return new FatFileLocation();

		if (!IsShortFileName(name))
			name = GetShortFileName(name);
		var existing = FindEntryByNameCore(name, directoryCluster);
		if (existing.IsValid)
		{
			if (!existing.IsDirectory)
				throw new InvalidOperationException("A file already uses this FAT name.");
			return existing;
		}

		var location = FindEmptyEntry(directoryCluster);
		if (!location.IsValid)
			return location;

		uint cluster = AllocateCluster();
		if (cluster == 0)
			return new FatFileLocation();

		var created = false;
		try
		{
			var result = InitializeDirectory(name, directoryCluster, location, cluster);
			created = true;
			return result;
		}
		finally
		{
			if (!created && !FreeClusterChain(cluster))
				throw new IOException("Unable to release failed FAT directory allocation.");
		}
	}

	private FatFileLocation InitializeDirectory(string name, uint directoryCluster, FatFileLocation location, uint cluster)
	{
		var directory = new DataBlock(ReadBlockChecked(location.DirectorySector, 1));
		directory.SetString(Entry.DOSName + location.DirectorySectorIndex * Entry.EntrySize, "            ", 11);
		SetShortFileName(directory, location.DirectorySectorIndex * Entry.EntrySize, name);
		directory.SetByte(Entry.FileAttributes + location.DirectorySectorIndex * Entry.EntrySize, (byte)FatFileAttributes.SubDirectory);
		directory.SetByte(Entry.Reserved + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetByte(Entry.CreationTimeFine + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.CreationTime + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.CreationDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastAccessDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastModifiedTime + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastModifiedDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.FirstCluster + location.DirectorySectorIndex * Entry.EntrySize, (ushort)cluster);
		if (FATType == FatType.FAT32)
			directory.SetUShort(Entry.EAIndex + location.DirectorySectorIndex * Entry.EntrySize, (ushort)(cluster >> 16));
		directory.SetUInt32(Entry.FileSize + location.DirectorySectorIndex * Entry.EntrySize, 0);

		var sector = GetSectorByCluster(cluster);
		var empty = new byte[bytesPerSector];
		for (var offset = 0u; offset < sectorsPerCluster; offset++)
			WriteBlockChecked(sector + offset, 1, empty);

		var entries = new DataBlock(empty);
		entries.SetString(Entry.DOSName, ".          ", 11);
		entries.SetByte(Entry.FileAttributes, (byte)FatFileAttributes.SubDirectory);
		entries.SetUShort(Entry.FirstCluster, (ushort)cluster);
		if (FATType == FatType.FAT32)
			entries.SetUShort(Entry.EAIndex, (ushort)(cluster >> 16));

		entries.SetString(Entry.DOSName + Entry.EntrySize, "..         ", 11);
		entries.SetByte(Entry.FileAttributes + Entry.EntrySize, (byte)FatFileAttributes.SubDirectory);
		entries.SetUShort(Entry.FirstCluster + Entry.EntrySize, (ushort)(directoryCluster == 0 ? (FATType == FatType.FAT32 ? rootCluster32 : 0) : directoryCluster));
		if (FATType == FatType.FAT32)
		{
			uint parentCluster = directoryCluster == 0 ? rootCluster32 : directoryCluster;
			entries.SetUShort(Entry.EAIndex + Entry.EntrySize, (ushort)(parentCluster >> 16));
		}
		WriteBlockChecked(sector, 1, entries.Data);
		WriteBlockChecked(location.DirectorySector, 1, directory.Data);

		location.FirstCluster = cluster;
		location.IsDirectory = true;
		return location;
	}

	private void ResizeClusterChain(uint firstCluster, uint directorySector, uint directorySectorIndex, uint requiredClusters)
	{
		if (requiredClusters == 0)
		{
			UpdateLengthCore(0, firstCluster, directorySector, directorySectorIndex);
			return;
		}

		uint at = firstCluster;
		if (at == 0)
		{
			at = AllocateFirstClusterCore(directorySector, directorySectorIndex);
			if (at == 0)
				throw new InvalidOperationException("Unable to allocate first FAT cluster.");
		}

		var visited = new List<uint>();
		uint addedHead = 0;
		uint addedAfter = 0;
		for (uint count = 1; count < requiredClusters; count++)
		{
			if (at < 2 || at - 2 >= totalClusters || visited.Contains(at))
				throw new InvalidOperationException("Invalid FAT cluster chain.");
			visited.Add(at);

			uint next = GetClusterEntryValue(at);
			if (IsClusterLast(next))
			{
				uint allocated = AddClusterCore(at);
				if (allocated == 0)
				{
					if (addedHead != 0 && (!SetClusterEntryValue(addedAfter, 0xFFFFFFFF) || !FreeClusterChain(addedHead)))
						throw new IOException("Unable to roll back FAT file growth.");
					throw new InvalidOperationException("Unable to extend FAT cluster chain.");
				}
				if (addedHead == 0)
				{
					addedHead = allocated;
					addedAfter = at;
				}
				at = allocated;
			}
			else
			{
				if (IsClusterFree(next) || IsClusterBad(next) || IsClusterReserved(next))
					throw new InvalidOperationException("Invalid FAT cluster chain.");
				at = next;
			}
		}

		if (at < 2 || at - 2 >= totalClusters || visited.Contains(at))
			throw new InvalidOperationException("Invalid FAT cluster chain.");

		uint extra = GetClusterEntryValue(at);
		if (!IsClusterLast(extra) && (IsClusterFree(extra) || IsClusterBad(extra) || IsClusterReserved(extra) || extra < 2 || extra - 2 >= totalClusters || visited.Contains(extra) || extra == at))
			throw new InvalidOperationException("Invalid FAT cluster chain.");
		if (!SetClusterEntryValue(at, 0xFFFFFFFF))
			throw new IOException("Unable to update FAT cluster chain.");
		if (!IsClusterLast(extra) && !IsClusterFree(extra) && extra >= 2 && !FreeClusterChain(extra))
			throw new IOException("Unable to free FAT cluster chain.");
	}

	private static bool IsShortFileName(string name)
	{
		if (name == null || name.Length != 11)
			return false;
		for (var i = 0; i < 11; i++)
		{
			char c = name[i];
			if (!IsValidFatCharacter(c))
				return false;
		}
		return true;
	}

	private static string GetShortFileName(string name)
	{
		name = name.Trim().ToUpper();
		var dot = name.LastIndexOf('.');
		var baseName = dot >= 0 ? name.Substring(0, dot) : name;
		var extension = dot >= 0 ? name.Substring(dot + 1) : string.Empty;
		baseName = baseName.TrimEnd();
		if (baseName.Length == 0)
			baseName = "FILE";

		baseName = ReplaceCharacter(baseName, ' ', '_');
		extension = ReplaceCharacter(extension, ' ', '_');

		if (baseName.Length > 8)
			baseName = baseName.Substring(0, 8);
		else
			baseName = PadRight(baseName, 8);

		if (extension.Length > 3)
			extension = extension.Substring(0, 3);
		else
			extension = PadRight(extension, 3);

		var chars = baseName + extension;
		var result = new char[11];
		for (var i = 0; i < 11; i++)
		{
			char c = chars[i];
			result[i] = IsValidFatCharacter(c) ? c : '_';
		}
		return new string(result);
	}

	private static string ReplaceCharacter(string value, char from, char to)
	{
		var characters = new char[value.Length];
		for (var i = 0; i < value.Length; i++)
			characters[i] = value[i] == from ? to : value[i];
		return new string(characters);
	}

	private static string PadRight(string value, int width)
	{
		if (value.Length >= width)
			return value;
		var characters = new char[width];
		for (var i = 0; i < width; i++)
			characters[i] = i < value.Length ? value[i] : ' ';
		return new string(characters);
	}

	private static void SetShortFileName(DataBlock directory, uint offset, string name)
	{
		for (var i = 0; i < 11; i++)
			directory.SetByte(Entry.DOSName + offset + (uint)i, (byte)name[i]);
	}

	/// <summary>
	/// Deletes the specified file or directory
	/// </summary>
	/// <param name="targetCluster">The target cluster.</param>
	/// <param name="directorySector">The directory sector.</param>
	/// <param name="directorySectorIndex">Index of the directory sector.</param>
	public void Delete(uint targetCluster, uint directorySector, uint directorySectorIndex)
	{
		lock (SyncRoot)
			DeleteCore(targetCluster, directorySector, directorySectorIndex);
	}

	internal void DeleteCore(uint targetCluster, uint directorySector, uint directorySectorIndex)
	{
		var entry = new DataBlock(ReadBlockChecked(directorySector, 1));

		entry.SetByte(Entry.DOSName + directorySectorIndex * Entry.EntrySize, (byte)FileNameAttribute.Deleted);

		WriteBlockChecked(directorySector, 1, entry.Data);

		if (!FreeClusterChain(targetCluster))
			throw new IOException("Unable to free FAT cluster chain.");
	}

	/// <summary>
	/// Sets the name of the volume.
	/// </summary>
	/// <param name="volumeName">Name of the volume.</param>
	public void SetVolumeName(string volumeName)
	{
		lock (SyncRoot)
			SetVolumeNameCore(volumeName);
	}

	private void SetVolumeNameCore(string volumeName)
	{
		if (VolumeLabel.Length > 8)
			VolumeLabel = VolumeLabel.Substring(0, 8);

		var location = FindVolumeEntry(0);

		if (!location.IsValid)
		{
			location = FindEmptyEntry(0);

			if (!location.IsValid)
				return; // TODO: something went wrong
		}

		var directory = new DataBlock(ReadBlockChecked(location.DirectorySector, 1));

		if (volumeName.Length > 8)
			volumeName = volumeName.Substring(0, 8);

		// Create Entry
		directory.SetString(Entry.DOSName + location.DirectorySectorIndex * Entry.EntrySize, "            ", 11);
		directory.SetString(Entry.DOSName + location.DirectorySectorIndex * Entry.EntrySize, volumeName);
		directory.SetByte(Entry.FileAttributes + location.DirectorySectorIndex * Entry.EntrySize, (byte)FatFileAttributes.VolumeLabel);
		directory.SetByte(Entry.Reserved + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetByte(Entry.CreationTimeFine + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.CreationTime + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.CreationDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastAccessDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastModifiedTime + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.LastModifiedDate + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUShort(Entry.FirstCluster + location.DirectorySectorIndex * Entry.EntrySize, 0);
		directory.SetUInt32(Entry.FileSize + location.DirectorySectorIndex * Entry.EntrySize, 0);

		WriteBlockChecked(location.DirectorySector, 1, directory.Data);
	}

	/// <summary>
	/// Frees the cluster chain.
	/// </summary>
	/// <param name="firstCluster">The first cluster.</param>
	/// <returns></returns>
	protected bool FreeClusterChain(uint firstCluster)
	{
		if (firstCluster == 0)
			return true;

		var visited = new List<uint>();
		uint at = firstCluster;

		while (at >= 2 && at - 2 < totalClusters && !visited.Contains(at))
		{
			visited.Add(at);
			uint next = GetClusterEntryValue(at);
			if (!SetClusterEntryValue(at, 0))
				return false;

			if (IsClusterLast(next) || IsClusterFree(next) || IsClusterBad(next) || IsClusterReserved(next))
				return true;

			at = next;
		}

		return false;
	}

	/// <summary>
	/// Finds the Nth cluster.
	/// </summary>
	/// <param name="start">The start.</param>
	/// <param name="count">The count.</param>
	/// <returns></returns>
	public uint FindNthCluster(uint start, uint count)
	{
		lock (SyncRoot)
			return FindNthClusterCore(start, count);
	}

	internal uint FindNthClusterCore(uint start, uint count)
	{
		if (start == 0)
			return 0;
		var at = start;
		var visited = new List<uint>();
		for (var index = 0u; index < count; index++)
		{
			if (at < 2 || at - 2 >= totalClusters || visited.Contains(at))
				throw new InvalidOperationException("Invalid FAT cluster chain.");
			visited.Add(at);
			at = GetClusterEntryValue(at);
			if (IsClusterLast(at))
				return 0;
			if (IsClusterFree(at) || IsClusterBad(at) || IsClusterReserved(at))
				throw new InvalidOperationException("Invalid FAT cluster chain.");
		}
		if (at < 2 || at - 2 >= totalClusters || visited.Contains(at))
			throw new InvalidOperationException("Invalid FAT cluster chain.");
		return at;
	}

	/// <summary>
	/// Gets the next cluster.
	/// </summary>
	/// <param name="start">The start.</param>
	/// <returns></returns>
	public uint GetNextCluster(uint start)
	{
		return FindNthCluster(start, 1);
	}

	protected uint lastFreeHint;

	/// <summary>
	/// Allocates the cluster.
	/// </summary>
	/// <returns></returns>
	protected uint AllocateCluster()
	{
		var limit = Math.Min(fatEntries, totalClusters + 2);
		if (limit <= 2)
			return 0;
		uint at = lastFreeHint + 1;
		if (at < 2 || at >= limit)
			at = 2;

		for (var remaining = limit - 2; remaining != 0; remaining--)
		{
			uint value = GetClusterEntryValue(at);

			if (IsClusterFree(value))
			{
				if (!SetClusterEntryValue(at, 0xFFFFFFFF /*endOfClusterMark*/))
					return 0;
				lastFreeHint = at;
				return at;
			}

			at++;

			if (at >= limit)
				at = 2;
		}

		return 0;   // mean no free space
	}

	/// <summary>
	/// Allocates the first cluster.
	/// </summary>
	/// <param name="directorySector">The directory sector.</param>
	/// <param name="directorySectorIndex">Index of the directory sector.</param>
	/// <returns></returns>
	public uint AllocateFirstCluster(uint directorySector, uint directorySectorIndex)
	{
		lock (SyncRoot)
			return AllocateFirstClusterCore(directorySector, directorySectorIndex);
	}

	internal uint AllocateFirstClusterCore(uint directorySector, uint directorySectorIndex)
	{
		uint newCluster = AllocateCluster();

		if (newCluster == 0)
			return 0;

		var linked = false;
		try
		{
			var entry = new DataBlock(ReadBlockChecked(directorySector, 1));
			var offset = directorySectorIndex * Entry.EntrySize;
			entry.SetUShort(Entry.FirstCluster + offset, (ushort)newCluster);
			if (FATType == FatType.FAT32)
				entry.SetUShort(Entry.EAIndex + offset, (ushort)(newCluster >> 16));
			WriteBlockChecked(directorySector, 1, entry.Data);
			linked = true;
			return newCluster;
		}
		finally
		{
			if (!linked && !FreeClusterChain(newCluster))
				throw new IOException("Unable to release failed FAT file allocation.");
		}
	}

	/// <summary>
	/// Adds the cluster.
	/// </summary>
	/// <param name="lastCluster">The last cluster.</param>
	/// <returns></returns>
	public uint AddCluster(uint lastCluster)
	{
		lock (SyncRoot)
			return AddClusterCore(lastCluster);
	}

	private uint AddClusterCore(uint lastCluster)
	{
		uint newCluster = AllocateCluster();

		if (newCluster == 0)
			return 0;

		var linked = false;
		try
		{
			linked = SetClusterEntryValue(lastCluster, newCluster);
			return linked ? newCluster : 0;
		}
		finally
		{
			if (!linked && !FreeClusterChain(newCluster))
				throw new IOException("Unable to release failed FAT file allocation.");
		}
	}

	//protected OpenFile ExtractFileInformation (MemoryBlock directory, uint index, OpenFile parent)
	//{
	//    uint offset = index * 32;

	//    byte first = directory.GetByte (offset + Entry.DOSName);

	//    if ((first == FileNameAttribute.LastEntry) || (first == FileNameAttribute.Deleted))
	//        return null;

	//    FileAttributes attribute = (FileAttributes)directory.GetByte (offset + Entry.FileAttributes);

	//    if (attribute == FileAttributes.LongFileName)
	//        return null;	// long file names are not supported

	//    byte second = directory.GetByte (offset + Entry.DOSName);

	//    if ((first == FileNameAttribute.Dot) && (first == FileNameAttribute.Dot))
	//        return null;

	//    OpenFile file = new OpenFile ();

	//    if ((attribute & FileAttributes.SubDirectory) != 0)
	//        file.Type = FileType.Directory;
	//    else
	//        file.Type = FileType.File;

	//    file.ReadOnly = ((attribute & FileAttributes.ReadOnly) == FileAttributes.ReadOnly);
	//    file.Hidden = ((attribute & FileAttributes.Hidden) == FileAttributes.Hidden);
	//    file.Archive = ((attribute & FileAttributes.Archive) == FileAttributes.Archive);
	//    file.System = ((attribute & FileAttributes.System) == FileAttributes.System);
	//    file.Size = directory.GetUInt (offset + Entry.FileSize);

	//    //TODO: build file name name.Trim()+'.'+ext.Trim()
	//    //string name = ByteBuffer.GetString(directory, 8, offset + Entry.DOSName);
	//    //string ext = ByteBuffer.GetString(directory, 3, offset + Entry.DOSExtension);

	//    file.Name = ExtractFileName (directory.Offset (index * 32));
	//    ushort cdate = directory.GetUShort (offset + Entry.CreationDate);
	//    ushort ctime = directory.GetUShort (offset + Entry.CreationTime);
	//    ushort mtime = directory.GetUShort (offset + Entry.LastModifiedTime);
	//    ushort mdate = directory.GetUShort (offset + Entry.LastModifiedDate);
	//    ushort adate = directory.GetUShort (offset + Entry.LastAccessDate);
	//    ushort msec = (ushort)(directory.GetByte (offset + Entry.CreationTimeFine) * 10);

	//    file.CreateTime.Year = (ushort)((cdate >> 9) + 1980);
	//    file.CreateTime.Month = (ushort)(((cdate >> 5) - 1) & 0x0F);
	//    file.CreateTime.Day = (ushort)(cdate & 0x1F);
	//    file.CreateTime.Hour = (ushort)(ctime >> 11);
	//    file.CreateTime.Month = (ushort)((ctime >> 5) & 0x0F);
	//    file.CreateTime.Second = (ushort)(((ctime & 0x1F) * 2) + (msec / 100));
	//    file.CreateTime.Milliseconds = (ushort)(msec / 20);

	//    file.LastModifiedTime.Year = (ushort)((mdate >> 9) + 1980);
	//    file.LastModifiedTime.Month = (ushort)((mdate >> 5) & 0x0F);
	//    file.LastModifiedTime.Day = (ushort)(mdate & 0x1F);
	//    file.LastModifiedTime.Hour = (ushort)(mtime >> 11);
	//    file.LastModifiedTime.Minute = (ushort)((mtime >> 5) & 0x3F);
	//    file.LastModifiedTime.Second = (ushort)((mtime & 0x1F) * 2);
	//    file.LastModifiedTime.Milliseconds = 0;

	//    file.LastAccessTime.Year = (ushort)((adate >> 9) + 1980);
	//    file.LastAccessTime.Month = (ushort)((adate >> 5) & 0x0F);
	//    file.LastAccessTime.Day = (ushort)(adate & 0x1F);

	//    file.Directory = parent;
	//    file._startdisklocation = directory.GetUShort (offset + Entry.FirstCluster);

	//    if (file.Type == FileType.Directory)
	//        file._startdisklocation = dataareastart + ((file._startdisklocation - 2) * sectorspercluster);

	//    file._position = 0;
	//    file._count = 0;

	//    return file;
	//}
}
