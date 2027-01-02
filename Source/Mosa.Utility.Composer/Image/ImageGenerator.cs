// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.FileSystem.FAT;
using Mosa.Utility.BootImage;

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// The Image Builder's own generator — not BootImage's Generator.Create.
/// It writes to a stream from the start, takes only concrete values
/// (no MosaSettings anywhere), and deploys no bootloader: bootloader
/// files arrive as container files, through the handlers. It builds
/// on the device and filesystem libraries (the partition and FAT
/// device pieces). v1: the first partition only. Names that are not
/// clean 8.3 names are written with VFAT long-file-name entries, so
/// the exact name survives on disk next to its short name.
/// </summary>
public static class ImageGenerator
{
	public static void Generate(ImageLayout layout, IReadOnlyList<ResolvedFile> files, Stream output)
		=> Generate(layout, files, [], output);

	public static void Generate(ImageLayout layout, IReadOnlyList<ResolvedFile> files, IReadOnlyList<string> folders, Stream output)
		=> Generate(layout, files, folders, new Dictionary<string, FatAttributes>(StringComparer.OrdinalIgnoreCase), output);

	public static void Generate(ImageLayout layout, IReadOnlyList<ResolvedFile> files, IReadOnlyList<string> folders, IReadOnlyDictionary<string, FatAttributes> folderAttributes, Stream output)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(folders);
		ArgumentNullException.ThrowIfNull(folderAttributes);
		ArgumentNullException.ThrowIfNull(output);

		if (layout.Partitions == null || layout.Partitions.Count == 0)
			throw new ArgumentException("The layout has no partition to build.", nameof(layout));

		if (!output.CanSeek || !output.CanWrite)
			throw new ArgumentException("The image output stream must be seekable and writable.", nameof(output));

		var partition = layout.Partitions[0];
		var totalBlocks = (ulong)(layout.DiskSize / ImageSizing.SectorSize);
		var startLba = (ulong)(partition.Offset / ImageSizing.SectorSize);
		var partitionBlocks = (ulong)(partition.Size / ImageSizing.SectorSize);

		using var driver = new StreamDiskDriver(output, totalBlocks);
		var diskDevice = new Device { DeviceDriver = driver };
		driver.Setup(diskDevice);
		driver.Initialize();
		driver.Start();

		if (layout.DiskType == "gpt")
		{
			GptWriter.Write(driver, partition, layout.BootCode);
		}
		else if (layout.DiskType == "mbr")
		{
			var mbr = new MasterBootBlock(driver)
			{
				DiskSignature = 0x12345678,
				Code = layout.BootCode
			};

			mbr.Partitions[0].Bootable = partition.Bootable;
			mbr.Partitions[0].StartLBA = startLba;
			mbr.Partitions[0].TotalBlocks = partitionBlocks;
			mbr.Partitions[0].PartitionType = MbrPartitionType(partition.Type);
			mbr.Write();
		}
		else
		{
			throw new ArgumentException($"The disk type '{layout.DiskType}' is not supported: 'mbr' or 'gpt' is expected.", nameof(layout));
		}

		var partitionDriver = new PartitionDeviceDriver();
		var device = new Device
		{
			Configuration = new DiskPartitionConfiguration
			{
				Index = 0,
				ReadOnly = false,
				StartLBA = startLba,
				TotalBlocks = partitionBlocks
			},
			DeviceDriver = partitionDriver,
			Parent = diskDevice
		};

		partitionDriver.Setup(device);
		partitionDriver.Initialize();
		partitionDriver.Start();

		var geometry = new DiskGeometry();
		geometry.GuessGeometry(totalBlocks);

		var fatSettings = new FatSettings
		{
			FATType = FatType.FAT32,
			FloppyMedia = false,
			VolumeLabel = partition.Label,
			SerialID = [0x4D, 0x4F, 0x53, 0x41], // "MOSA"
			SectorsPerTrack = geometry.SectorsPerTrack,
			NumberOfHeads = geometry.Heads,
			HiddenSectors = checked((uint)startLba),
			OSBootCode = null
		};

		var fat = new FatFileSystem(partitionDriver);

		if (!fat.Format(fatSettings))
			throw new InvalidOperationException($"The FAT32 format of the partition '{partition.Name}' failed: the layout's geometry is not formattable.");

		var plans = PlanNames(files, folders);
		var directories = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase) { [string.Empty] = 0 };

		foreach (var folder in folders)
			GetDirectory(fat, partitionDriver, directories, plans, folderAttributes, folder);

		foreach (var resolved in files)
			WriteFile(fat, partitionDriver, directories, plans, folderAttributes, resolved);

		// Limine's first sector is useless without its second stage; other boot code is written as given.
		if (layout.BootCode != null && LimineV12.IsBootCode(layout.BootCode))
			LimineV12.Deploy(output);

		output.Flush();
	}

	/// <summary>
	/// Decides the on-disk name of every entry of every directory
	/// before anything is written, in the order the entries are
	/// created: explicit folders first, then the files (each file's
	/// folder chain ahead of the file itself).
	/// </summary>
	private static Dictionary<string, DirectoryNamePlan> PlanNames(IReadOnlyList<ResolvedFile> files, IReadOnlyList<string> folders)
	{
		var entriesByDirectory = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		void AddEntry(string directory, string name)
		{
			if (!entriesByDirectory.TryGetValue(directory, out var list))
				entriesByDirectory[directory] = list = new List<string>();

			foreach (var existing in list)
			{
				if (string.Equals(existing, name, StringComparison.OrdinalIgnoreCase))
					return;
			}

			list.Add(name);
		}

		void AddFolderChain(string path)
		{
			var current = string.Empty;

			foreach (var part in path.Split('\\'))
			{
				AddEntry(current, part);
				current = current.Length == 0 ? part : current + "\\" + part;
			}
		}

		foreach (var folder in folders)
		{
			var trimmed = folder.Trim('\\');

			if (trimmed.Length > 0)
				AddFolderChain(trimmed);
		}

		foreach (var file in files)
		{
			var directory = DirectoryOf(file.TargetPath);

			if (directory.Length > 0)
				AddFolderChain(directory);

			AddEntry(directory, BaseName(file.TargetPath));
		}

		var plans = new Dictionary<string, DirectoryNamePlan>(StringComparer.OrdinalIgnoreCase);

		foreach (var pair in entriesByDirectory)
			plans[pair.Key] = DirectoryNamePlan.Create(pair.Value);

		return plans;
	}

	private static DirectoryNamePlan GetPlan(Dictionary<string, DirectoryNamePlan> plans, string directory, string path)
		=> plans.TryGetValue(directory, out var plan)
			? plan
			: throw new InvalidOperationException($"The directory of '{path}' is not in the image's name plan.");

	/// <summary>
	/// Creates one directory entry through the filesystem. When the
	/// entry's name needs long-file-name entries, placeholder files
	/// first reserve the slots in front of the entry's own slot, the
	/// entry is created with its planned short name, and the
	/// placeholders are overwritten with the long-name bytes.
	/// </summary>
	private static FatFileLocation CreateEntry(FatFileSystem fat, PartitionDeviceDriver partition, DirectoryNamePlan plan, uint directoryCluster, PlannedEntry entry, string displayPath, Func<string, FatFileLocation> create)
	{
		if (!entry.NeedsLongName)
			return create(entry.ShortName);

		byte[][] longEntries;
		try
		{
			longEntries = FatLongFileName.Encode(entry.Name, entry.ShortName);
		}
		catch (ArgumentException exception)
		{
			throw new InvalidOperationException($"The name '{entry.Name}' ('{displayPath}') cannot be written as a long file name: {exception.Message}", exception);
		}

		var slots = new List<FatFileLocation>(longEntries.Length);

		for (var count = 0; count < longEntries.Length; count++)
		{
			var placeholder = fat.CreateFile(plan.AllocatePlaceholder(), FatFileAttributes.Archive, directoryCluster);
			if (!placeholder.IsValid)
				throw new IOException($"Unable to reserve a directory entry for the long file name of '{displayPath}' in the image.");

			slots.Add(placeholder);
		}

		var location = create(entry.ShortName);

		if (!location.IsValid)
			return location;

		for (var index = 0; index < longEntries.Length; index++)
		{
			var slot = slots[index];
			var sector = partition.ReadBlock(slot.DirectorySector, 1);
			longEntries[index].CopyTo(sector, checked((int)slot.DirectorySectorIndex * 32));
			if (!partition.WriteBlock(slot.DirectorySector, 1, sector))
				throw new IOException($"Unable to write the long file name entry for '{displayPath}' in the image.");
		}

		return location;
	}

	private static byte MbrPartitionType(string type)
	{
		if (string.IsNullOrEmpty(type) || type.Equals("fat", StringComparison.OrdinalIgnoreCase))
			return PartitionType.FAT32;

		var text = type.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? type[2..] : type;

		if (byte.TryParse(text, global::System.Globalization.NumberStyles.HexNumber, null, out var value))
			return value;

		throw new FormatException($"The partition type '{type}' is not a friendly name or an MBR hex type byte. A raw GPT GUID applies to GPT disks only.");
	}

	private static uint GetDirectory(FatFileSystem fat, PartitionDeviceDriver partition, Dictionary<string, uint> directories, Dictionary<string, DirectoryNamePlan> plans, IReadOnlyDictionary<string, FatAttributes> folderAttributes, string path)
	{
		path = path.Trim('\\');
		if (path.Length == 0)
			return 0;

		if (directories.TryGetValue(path, out var cluster))
			return cluster;

		var parentPath = DirectoryOf(path);
		var parent = GetDirectory(fat, partition, directories, plans, folderAttributes, parentPath);
		var plan = GetPlan(plans, parentPath, path);
		var entry = plan.GetEntry(BaseName(path));

		var location = CreateEntry(fat, partition, plan, parent, entry, path,
			shortName => fat.CreateDirectory(shortName, parent));

		if (!location.IsValid)
			throw new IOException($"Unable to create the directory '{path}' in the image.");

		if (folderAttributes.TryGetValue(path, out var attributes) && attributes != FatAttributes.None)
			SetDirectoryAttributes(partition, location, attributes);

		directories[path] = location.FirstCluster;
		return location.FirstCluster;
	}

	private static void WriteFile(FatFileSystem fat, PartitionDeviceDriver partition, Dictionary<string, uint> directories, Dictionary<string, DirectoryNamePlan> plans, IReadOnlyDictionary<string, FatAttributes> folderAttributes, ResolvedFile resolved)
	{
		var directoryPath = DirectoryOf(resolved.TargetPath);
		var directory = GetDirectory(fat, partition, directories, plans, folderAttributes, directoryPath);
		var plan = GetPlan(plans, directoryPath, resolved.TargetPath);
		var entry = plan.GetEntry(BaseName(resolved.TargetPath));

		var location = CreateEntry(fat, partition, plan, directory, entry, resolved.TargetPath,
			shortName => fat.CreateFile(shortName, ToFatAttributes(resolved.Attributes), directory));

		if (!location.IsValid)
			throw new IOException($"Unable to create the file '{resolved.TargetPath}' in the image.");

		using var source = resolved.File.OpenRead();
		using var target = new FatFileStream(fat, location);

		if (resolved.File.Length is { } length)
			target.SetLength(length);

		source.CopyTo(target);
		target.Flush();
	}

	private static void SetDirectoryAttributes(PartitionDeviceDriver partition, FatFileLocation location, FatAttributes attributes)
	{
		var sector = partition.ReadBlock(location.DirectorySector, 1);
		var offset = checked((int)location.DirectorySectorIndex * 32);

		sector[offset + 11] |= (byte)ToFatAttributes(attributes);

		if (!partition.WriteBlock(location.DirectorySector, 1, sector))
			throw new IOException("Unable to write the directory attributes in the image.");
	}

	private static FatFileAttributes ToFatAttributes(FatAttributes attributes)
	{
		var result = (FatFileAttributes)0;

		if ((attributes & FatAttributes.ReadOnly) != 0) result |= FatFileAttributes.ReadOnly;
		if ((attributes & FatAttributes.Hidden) != 0) result |= FatFileAttributes.Hidden;
		if ((attributes & FatAttributes.System) != 0) result |= FatFileAttributes.System;
		if ((attributes & FatAttributes.Archive) != 0) result |= FatFileAttributes.Archive;
		return result;
	}

	private static string DirectoryOf(string path)
	{
		var separator = path.LastIndexOf('\\');

		return separator < 0 ? string.Empty : path[..separator];
	}

	private static string BaseName(string path)
	{
		var separator = path.LastIndexOf('\\');

		return separator < 0 ? path : path[(separator + 1)..];
	}
}
