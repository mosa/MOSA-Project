// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.FileSystem.FAT;

namespace Mosa.Utility.BootImage;

/// <summary>
/// Generator
/// </summary>
public static class Generator
{
	private const int SectorSize = 512;

	/// <summary>
	/// Creates the specified options.
	/// </summary>
	/// <param name="options">The options.</param>
	public static void Create(BootImageOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(options.IncludeFiles);
		if (options.SerialID == null || options.SerialID.Length != 4)
			throw new ArgumentException("The volume serial ID must contain exactly four bytes.", nameof(options));

		if (options.RootLongFileNames)
			ValidateLongFileNames(options);

		var blockCount = options.BlockCount;
		if (options.FileSystem == FileSystem.FAT32)
		{
			var minimum = Fat32ImageSizing.GetMinimumImageBlocks(options);
			var overhead = Fat32ImageSizing.GetPartitionOverhead(options.ImageFirmware);
			if (blockCount == 0)
				blockCount = minimum;
			else if (blockCount < minimum || blockCount <= overhead || !Fat32ImageSizing.Fits(options, blockCount - overhead))
				throw new ArgumentException($"The requested FAT32 image size is invalid or too small. Minimum: {minimum} sectors ({minimum / 2048} MiB).", nameof(options));
		}
		else if (blockCount == 0)
		{
			blockCount = 2048 * 4 + 1;
			foreach (var file in options.IncludeFiles)
			{
				blockCount = checked(blockCount + (uint)file.Content.Length / SectorSize + 10);
			}
		}

		if (File.Exists(options.DiskImageFileName))
		{
			File.Delete(options.DiskImageFileName);
		}

		var diskGeometry = new DiskGeometry();
		diskGeometry.GuessGeometry(blockCount);

		// Create disk image file
		using (var diskDeviceDriver = new BlockFileStreamDriver(options.DiskImageFileName))
		{
			var diskDevice = new Device { DeviceDriver = diskDeviceDriver };

			// Setup device -- required as part of framework in operating system
			diskDeviceDriver.Setup(diskDevice);
			diskDeviceDriver.Initialize();
			diskDeviceDriver.Start();

			/*if (options.ImageFormat == ImageFormat.VDI)
			{
				// Create header
				var header = VDI.CreateHeader(
					blockCount,
					options.MediaGuid.ToByteArray(),
					options.MediaLastSnapGuid.ToByteArray(),
					diskGeometry
				);

				diskDeviceDriver.WriteBlock(0, 1, header);

				var map = VDI.CreateImageMap(blockCount);

				diskDeviceDriver.WriteBlock(1, (uint)(map.Length / SectorSize), map);

				diskDeviceDriver.BlockOffset = 1 + (uint)(map.Length / 512);
			}*/

			// Expand disk image
			diskDeviceDriver.WriteBlock(blockCount - 1, 1, new byte[SectorSize]);

			// Create partition device driver
			var partitionDevice = new PartitionDeviceDriver();

			// Setup partition configuration
			var configuration = new DiskPartitionConfiguration
			{
				Index = 0,
				ReadOnly = false,
			};

			if (options.ImageFirmware == ImageFirmware.Bios)
			{
				// Create master boot block record
				var mbr = new MasterBootBlock(diskDeviceDriver)
				{
					// Setup partition entry
					DiskSignature = 0x12345678,
					Code = null
				};

				mbr.Partitions[0].Bootable = true;
				mbr.Partitions[0].StartLBA = 2048;
				mbr.Partitions[0].TotalBlocks = blockCount - mbr.Partitions[0].StartLBA;
				mbr.Partitions[0].PartitionType = options.FileSystem switch
				{
					FileSystem.FAT12 => PartitionType.FAT12,
					FileSystem.FAT16 => PartitionType.FAT16,
					FileSystem.FAT32 => PartitionType.FAT32,
					_ => throw new NotImplementedException()
				};

				mbr.Write();

				configuration.StartLBA = mbr.Partitions[0].StartLBA;
				configuration.TotalBlocks = mbr.Partitions[0].TotalBlocks;
			}
			else if (options.ImageFirmware == ImageFirmware.Uefi)
			{
				// Create protective MBR
				var mbr = new MasterBootBlock(diskDeviceDriver)
				{
					// Setup partition entry
					DiskSignature = 0x12345678,
					Code = null
				};

				mbr.Partitions[0].Bootable = false;
				mbr.Partitions[0].StartLBA = 1;
				mbr.Partitions[0].TotalBlocks = blockCount - mbr.Partitions[0].StartLBA;
				mbr.Partitions[0].PartitionType = PartitionType.GPT; // GPT protective MBR ID

				mbr.Write();

				// Create GUID partition table
				var gpt = new GuidPartitionTable(diskDeviceDriver);

				gpt.Write();

				configuration.StartLBA = GuidPartitionTable.PartitionStartLba;
				configuration.TotalBlocks = checked((uint)gpt.PartitionBlockCount);
			}
			else
			{
				configuration.StartLBA = 0;
				configuration.TotalBlocks = checked((uint)diskDeviceDriver.TotalBlocks);
			}

			// Setup device -- required as part of framework in operating system
			var device = new Device
			{
				Configuration = configuration,
				DeviceDriver = partitionDevice,
				Parent = diskDevice
			};

			// Setup and initialize
			partitionDevice.Setup(device);
			partitionDevice.Initialize();
			partitionDevice.Start();

			// Set FAT settings
			var fatSettings = new FatSettings
			{
				FATType = options.FileSystem switch
				{
					FileSystem.FAT12 => FatType.FAT12,
					FileSystem.FAT16 => FatType.FAT16,
					FileSystem.FAT32 => FatType.FAT32,
					_ => throw new NotImplementedException()
				},
				FloppyMedia = false,
				VolumeLabel = options.VolumeLabel,
				SerialID = options.SerialID,
				SectorsPerTrack = diskGeometry.SectorsPerTrack,
				NumberOfHeads = diskGeometry.Heads,
				HiddenSectors = checked((uint)configuration.StartLBA),
				OSBootCode = null
			};

			// Create FAT file system
			var fat = new FatFileSystem(partitionDevice);

			if (!fat.Format(fatSettings))
			{
				throw new Exception("ERROR: Invalid FAT settings");
			}

			if (options.FileSystem != FileSystem.FAT32)
				fat.SetVolumeName(options.VolumeLabel);

			var directories = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase) { [""] = 0 };
			var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var reservedAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var nextAlias = 0;
			if (options.RootLongFileNames)
			{
				foreach (var file in options.IncludeFiles)
				{
					var rootName = options.ImageFirmware == ImageFirmware.Uefi ? file.Filename.Split(['/', '\\'])[0] : Path.GetFileName(file.Filename);
					if (!NeedsLongFileName(rootName))
						reservedAliases.Add(ToShortName(rootName));
				}
			}

			foreach (var includeFile in options.IncludeFiles)
			{
				var fileAttributes = new FatFileAttributes();
				if (includeFile.Archive) fileAttributes |= FatFileAttributes.Archive;
				if (includeFile.ReadOnly) fileAttributes |= FatFileAttributes.ReadOnly;
				if (includeFile.Hidden) fileAttributes |= FatFileAttributes.Hidden;
				if (includeFile.System) fileAttributes |= FatFileAttributes.System;

				var directory = 0u;
				string newname;
				string longName = null;
				if (options.ImageFirmware == ImageFirmware.Uefi)
				{
					var parts = includeFile.Filename.Split(['/', '\\'], StringSplitOptions.None);
					if (parts.Length == 0 || parts.Any(string.IsNullOrEmpty))
						throw new ArgumentException($"Invalid image path: {includeFile.Filename}");
					var path = "";
					for (var index = 0; index < parts.Length - 1; index++)
					{
						var parent = directory;
						path = path.Length == 0 ? parts[index] : path + "/" + parts[index];
						if (files.Contains(path))
							throw new ArgumentException($"Image path is already a file: {path}");
						if (!directories.TryGetValue(path, out directory))
						{
							directory = CreateDirectory(fat, parts[index], parent);
							directories.Add(path, directory);
						}
					}
					longName = options.RootLongFileNames && directory == 0 && NeedsLongFileName(parts[^1]) ? parts[^1] : null;
					newname = longName == null ? ToShortName(parts[^1]) : AllocateAlias(reservedAliases, ref nextAlias);
					path = path.Length == 0 ? parts[^1] : path + "/" + parts[^1];
					if (directories.ContainsKey(path) || !files.Add(path))
						throw new ArgumentException($"Duplicate image path: {path}");
				}
				else
				{
					var filename = Path.GetFileName(includeFile.Filename);
					longName = options.RootLongFileNames && NeedsLongFileName(filename) ? filename : null;
					newname = longName == null
						? (Path.GetFileNameWithoutExtension(filename).PadRight(8).Substring(0, 8) + Path.GetExtension(filename).PadRight(4).Substring(1, 3)).ToUpperInvariant()
						: AllocateAlias(reservedAliases, ref nextAlias);
					if (!files.Add(longName ?? newname))
						throw new ArgumentException($"Duplicate image short name: {includeFile.Filename}");
				}

				var longEntries = longName == null ? null : FatLongFileName.Encode(longName, newname);
				var longLocations = longEntries == null ? null : new List<FatFileLocation>(longEntries.Length);
				if (longEntries != null)
				{
					foreach (var entry in longEntries)
					{
						var placeholder = fat.CreateFile(AllocateAlias(reservedAliases, ref nextAlias), FatFileAttributes.Archive, 0);
						if (!placeholder.IsValid)
							throw new IOException("Unable to reserve long filename directory entries.");
						longLocations.Add(placeholder);
					}
				}

				var location = fat.CreateFile(newname, fileAttributes, directory);

				if (!location.IsValid)
					throw new Exception("Unable to write file");

				if (longEntries != null)
				{
					for (var index = 0; index < longEntries.Length; index++)
					{
						var slot = longLocations[index];
						var sector = partitionDevice.ReadBlock(slot.DirectorySector, 1);
						longEntries[index].CopyTo(sector, checked((int)slot.DirectorySectorIndex * 32));
						if (!partitionDevice.WriteBlock(slot.DirectorySector, 1, sector))
							throw new IOException("Unable to write long filename directory entry.");
					}
				}

				var fatFileStream = new FatFileStream(fat, location);
				// The complete length is known; avoid extending directory metadata for every byte.
				fatFileStream.SetLength(includeFile.Content.Length);
				fatFileStream.Write(includeFile.Content, 0, includeFile.Content.Length);
				fatFileStream.Flush();
			}

			if (options.ImageFormat == ImageFormat.VHD)
			{
				// Create footer
				var footer = VHD.CreateFooter(
					blockCount,
					(uint)(DateTime.Now - new DateTime(2000, 1, 1, 0, 0, 0)).Seconds,
					options.MediaGuid.ToByteArray(),
					diskGeometry
				);

				diskDeviceDriver.WriteBlock(blockCount, 1, footer);
			}
		}

		// Not needed for UEFI
		if (options.ImageFirmware == ImageFirmware.Bios)
		{
			if (options.LimineV12Bios)
				LimineV12.Deploy(options.DiskImageFileName);
			else
				Limine.Deploy(options.DiskImageFileName);
		}
	}

	private static void ValidateLongFileNames(BootImageOptions options)
	{
		var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "" };
		var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var rootEntries = options.FileSystem == FileSystem.FAT32 ? 0 : 1;

		foreach (var file in options.IncludeFiles)
		{
			ArgumentNullException.ThrowIfNull(file);
			ArgumentNullException.ThrowIfNull(file.Content);
			ArgumentException.ThrowIfNullOrEmpty(file.Filename);
			var parts = options.ImageFirmware == ImageFirmware.Uefi
				? file.Filename.Split(['/', '\\'], StringSplitOptions.None)
				: [Path.GetFileName(file.Filename)];
			if (parts.Any(string.IsNullOrEmpty))
				throw new ArgumentException($"Invalid image path: {file.Filename}");

			var path = "";
			for (var index = 0; index < parts.Length - 1; index++)
			{
				ToShortName(parts[index]);
				path = path.Length == 0 ? parts[index] : path + "/" + parts[index];
				if (files.Contains(path))
					throw new ArgumentException($"Image path is already a file: {path}");
				if (directories.Add(path) && index == 0)
					rootEntries++;
			}

			var name = parts[^1];
			var isRoot = path.Length == 0;
			if (isRoot && NeedsLongFileName(name))
			{
				rootEntries += FatLongFileName.Encode(name, "~0000000LNG").Length;
			}
			else
			{
				ToShortName(name);
			}

			if (isRoot)
				rootEntries++;
			path = isRoot ? name : path + "/" + name;
			if (directories.Contains(path) || !files.Add(path))
				throw new ArgumentException($"Duplicate image path: {path}");
		}

		if (options.FileSystem != FileSystem.FAT32 && rootEntries > 512)
			throw new ArgumentException("The fixed FAT root directory cannot hold all included files.", nameof(options));
	}

	private static uint CreateDirectory(FatFileSystem fat, string name, uint parent)
	{
		var location = fat.CreateFile(ToShortName(name), FatFileAttributes.SubDirectory, parent);
		if (!location.IsValid)
			throw new IOException($"Unable to create directory {name}.");
		var cluster = fat.AllocateFirstCluster(location.DirectorySector, location.DirectorySectorIndex);
		if (cluster == 0)
			throw new IOException($"Unable to allocate directory {name}.");

		var data = new byte[fat.ClusterSizeInBytes];
		WriteDotEntry(data, 0, ".", cluster);
		WriteDotEntry(data, 32, "..", parent);
		if (!fat.WriteCluster(cluster, data))
			throw new IOException($"Unable to write directory {name}.");
		return cluster;
	}

	private static void WriteDotEntry(byte[] data, int offset, string name, uint cluster)
	{
		for (var index = 0; index < 11; index++)
			data[offset + index] = (byte)' ';
		for (var index = 0; index < name.Length; index++)
			data[offset + index] = (byte)name[index];
		data[offset + 11] = (byte)FatFileAttributes.SubDirectory;
		data[offset + 20] = (byte)(cluster >> 16);
		data[offset + 21] = (byte)(cluster >> 24);
		data[offset + 26] = (byte)cluster;
		data[offset + 27] = (byte)(cluster >> 8);
	}

	internal static bool NeedsLongFileName(string name)
	{
		var parts = name.ToUpperInvariant().Split('.');
		if (parts.Length > 2 || parts[0].Length is 0 or > 8 || (parts.Length == 2 && parts[1].Length is 0 or > 3))
			return true;

		return string.Concat(parts).Any(character => !(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '$' or '~'));
	}

	private static string AllocateAlias(HashSet<string> reserved, ref int nextAlias)
	{
		while (nextAlias < 10000000)
		{
			var alias = $"~{nextAlias++:D7}LNG";
			if (reserved.Add(alias))
				return alias;
		}

		throw new IOException("No short aliases remain for long filenames.");
	}

	private static string ToShortName(string name)
	{
		var parts = name.ToUpperInvariant().Split('.');
		if (parts.Length > 2 || parts[0].Length is 0 or > 8 || (parts.Length == 2 && parts[1].Length is 0 or > 3))
			throw new ArgumentException($"Image path component is not an 8.3 name: {name}");
		foreach (var character in string.Concat(parts))
		{
			if (!(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '$' or '~'))
				throw new ArgumentException($"Unsupported character in image path component: {name}");
		}
		return parts[0].PadRight(8) + (parts.Length == 2 ? parts[1] : "").PadRight(3);
	}
}
