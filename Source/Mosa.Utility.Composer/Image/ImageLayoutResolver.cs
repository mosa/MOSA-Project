// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// Resolves the layout from the final container — after the
/// specification handler (or the default handler) and any injection
/// handler have run — into a concrete <see cref="ImageLayout"/>:
/// relative sizes and defaults to concrete values (T3). Everything is
/// read from the container's pairs, so the override precedence of
/// Composer specification §8 step 1 is simply the order the handlers
/// placed their pairs: the defaults (§8.1.a), the specification, the
/// pairs carried in the system package, then the injection.
/// </summary>
internal static class ImageLayoutResolver
{
	private const long AlignmentSectors = 2048; // partitions start 1 MiB-aligned
	private const long GptTrailingSectors = 33; // backup entries + backup header

	public static ImageLayout Resolve(VirtualContainer container, out string bootCodeName)
	{
		var platform = container.GetValue("platform")
			?? throw new InvalidOperationException("The platform cannot be resolved: the input carries no platform= pair (Composer specification §8.1).");

		var partitions = ImageSpecification.ReadPartitions(container.NameValues);

		if (partitions.Count > 1)
			throw new NotSupportedException($"The specification defines {partitions.Count} partitions: the first build builds a single partition (partition 0) only. Remove the partition pairs for partitions 1 to {partitions[^1].Index}, or wait for multi-partition support.");

		var partitionSpec = partitions.Count > 0 ? partitions[0] : null;

		if (partitionSpec?.Image != null)
			throw new NotSupportedException($"Partition 0 is filled from the prebuilt image '{partitionSpec.Image}' (partition-image-0): filling a partition from an image is not part of the first build.");

		var fileSystem = partitionSpec?.FileSystem ?? "fat32";

		if (!fileSystem.Equals("fat32", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException($"The filesystem '{fileSystem}' is not supported by the first build: v1 builds FAT32 only.");

		// Content: the files the container's commands place, plus the kernel.
		var placement = FilePlacement.Resolve(container);
		var lengths = new List<long>();
		var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (var resolved in placement.Files)
		{
			lengths.Add(ImageSizing.GetLength(resolved.File));
			var directory = DirectoryOf(resolved.TargetPath);
			while (directory.Length > 0)
			{
				directories.Add(directory);
				directory = DirectoryOf(directory);
			}
		}

		foreach (var folder in placement.Folders)
			directories.Add(folder);

		// Disk type: the container's pair, then §8.1.a.
		var diskType = (container.GetValue("disktype") ?? (IsX86(platform) ? "mbr" : "gpt")).ToLowerInvariant();

		if (diskType is not ("mbr" or "gpt"))
			throw new FormatException($"The disktype '{diskType}' is not valid: 'mbr' or 'gpt' is expected.");

		// Partition offset.
		var startSectors = AlignmentSectors;

		if (partitionSpec?.Offset != null)
		{
			var offsetBytes = SizeValue.ParseAmount(partitionSpec.Offset, "partition-offset-0");
			startSectors = Math.Max(1, (offsetBytes + ImageSizing.SectorSize - 1) / ImageSizing.SectorSize);
		}

		// Disk size, when it is fixed up front (a rest partition needs it).
		var diskSizeText = container.GetValue("disksize");
		var diskSizeSpec = SizeValue.Parse(diskSizeText ?? "auto", "disksize");
		var trailingSectors = diskType == "gpt" ? GptTrailingSectors : 0;

		// Partition size.
		var sizeText = partitionSpec?.Size ?? "auto";
		var sizeSpec = SizeValue.Parse(sizeText, "partition-size-0");
		long partitionSectors;

		switch (sizeSpec.Kind)
		{
			case SizeKind.Fixed:
				partitionSectors = sizeSpec.Amount / ImageSizing.SectorSize;
				if (partitionSectors < ImageSizing.Fat32MinimumSectors())
					partitionSectors = ImageSizing.Fat32MinimumSectors(); // the FAT32 minimum is silent (§8.2)
				if (ImageSizing.ContentSectors(lengths, directories.Count, 0) > partitionSectors)
					throw new InvalidOperationException($"The partition size '{sizeText}' is too small for the content ({lengths.Sum()} bytes in {lengths.Count} files).");
				break;

			case SizeKind.Plus:
				var inflated = new List<long>(lengths) { sizeSpec.Amount };
				partitionSectors = ImageSizing.ContentSectors(inflated, directories.Count, ImageSizing.Fat32MinimumSectors());
				break;

			case SizeKind.Rest when diskSizeSpec.Kind == SizeKind.Fixed:
				partitionSectors = diskSizeSpec.Amount / ImageSizing.SectorSize - startSectors - trailingSectors;
				if (partitionSectors < ImageSizing.Fat32MinimumSectors())
					throw new InvalidOperationException($"The disksize '{diskSizeText}' leaves {partitionSectors} sectors for the partition, below the FAT32 minimum.");
				if (ImageSizing.ContentSectors(lengths, directories.Count, 0) > partitionSectors)
					throw new InvalidOperationException("The content does not fit in the space the disksize leaves for the partition.");
				break;

			default: // Auto, and Rest without a fixed disk size
				partitionSectors = ImageSizing.ContentSectors(lengths, directories.Count, ImageSizing.Fat32MinimumSectors());
				break;
		}

		// Disk size.
		long diskSectors = diskSizeSpec.Kind switch
		{
			SizeKind.Fixed => diskSizeSpec.Amount / ImageSizing.SectorSize,
			SizeKind.Plus => RoundUpToMiB(startSectors + partitionSectors + trailingSectors + diskSizeSpec.Amount / ImageSizing.SectorSize),
			_ => RoundUpToMiB(startSectors + partitionSectors + trailingSectors)
		};

		if (diskSectors < startSectors + partitionSectors + trailingSectors)
			throw new InvalidOperationException($"The disksize '{diskSizeText}' is too small for the partition it must hold.");

		// Boot code: the named file is in the container (a component
		// supplied it), or there is none and the area stays all zeros.
		bootCodeName = string.IsNullOrEmpty(container.GetValue("bootcode"))
			? null
			: container.GetValue("bootcode");

		byte[] bootCode = null;
		if (bootCodeName != null)
		{
			var bootFile = container.GetFile(bootCodeName)
				?? throw new InvalidOperationException($"The bootcode file '{bootCodeName}' is not in the container.");

			if (bootFile.IsMetadata)
				throw new InvalidOperationException($"The metadata file '{bootCodeName}' cannot be used as bootcode.");

			using var stream = bootFile.OpenRead();
			using var memory = new MemoryStream();
			stream.CopyTo(memory);
			bootCode = memory.ToArray();
		}

		var label = partitionSpec?.Label ?? "mosa";

		if (label.Length > 11)
			label = label[..11]; // the FAT limit is silent (§8.2)

		var partition = new PartitionLayout
		{
			Index = 0,
			Name = partitionSpec?.Name,
			Size = partitionSectors * ImageSizing.SectorSize,
			Offset = startSectors * ImageSizing.SectorSize,
			Type = partitionSpec?.Type,
			FileSystem = "fat32",
			Label = label,
			Bootable = partitionSpec?.Bootable == null || ParseBool(partitionSpec.Bootable, "partition-bootable-0")
		};

		return new ImageLayout
		{
			DiskType = diskType,
			Platform = platform,
			DiskSize = diskSectors * ImageSizing.SectorSize,
			BootCode = bootCode,
			Partitions = [partition]
		};
	}

	/// <summary>
	/// Records the layout's final pairs in the container, as built
	/// (Composer specification §8.6), in the numbered-pair form.
	/// </summary>
	public static void RecordPairs(VirtualContainer container, ImageLayout layout, string bootCodeName)
	{
		var partition = layout.Partitions[0];

		container.Add("disktype", layout.DiskType);
		container.Add("disksize", SizeValue.Format(layout.DiskSize));
		container.Add("bootcode", bootCodeName ?? string.Empty);
		if (partition.Name != null)
			container.Add($"partition-name-{partition.Index}", partition.Name);
		container.Add($"partition-size-{partition.Index}", SizeValue.Format(partition.Size));
		if (partition.Type != null)
			container.Add($"partition-type-{partition.Index}", partition.Type);
		container.Add($"partition-filesystem-{partition.Index}", partition.FileSystem);
		container.Add($"partition-label-{partition.Index}", partition.Label);
		container.Add($"partition-bootable-{partition.Index}", partition.Bootable ? "true" : "false");
	}

	private static bool IsX86(string platform) => platform.Equals("x86", StringComparison.OrdinalIgnoreCase);

	private static bool ParseBool(string value, string name)
	{
		if (value.Equals("true", StringComparison.OrdinalIgnoreCase))
			return true;
		if (value.Equals("false", StringComparison.OrdinalIgnoreCase))
			return false;
		throw new FormatException($"The {name} value '{value}' is not valid: 'true' or 'false' is expected.");
	}

	private static long RoundUpToMiB(long sectors)
		=> (sectors + ImageSizing.SectorsPerMiB - 1) / ImageSizing.SectorsPerMiB * ImageSizing.SectorsPerMiB;

	private static string DirectoryOf(string path)
	{
		var separator = path.LastIndexOf('\\');

		return separator < 0 ? string.Empty : path[..separator];
	}
}
