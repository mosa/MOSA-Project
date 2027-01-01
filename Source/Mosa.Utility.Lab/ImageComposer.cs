// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Mosa.Utility.BootImage;
using FrameworkDevice = Mosa.DeviceSystem.Framework.Device;

namespace Mosa.Utility.Lab;

// The image builder (spec 13.3): executes a build script -
// image specification plus per-partition layout - and
// produces a disk image and a build report. Written to the
// v4 module boundary: it takes a parsed script, an output
// path, and any files the caller wants injected (the lab
// injects its limine.conf and the boot binaries; a standalone
// app injects its own or none), and it knows nothing of
// devices, homes, filing, or lab services.
public static class ImageComposer
{
	private const int Sector = 512;
	private const int AlignSectors = 2048; // 1 MiB

	private sealed class Layout
	{
		public List<string> Directories = new();
		public List<(string Path, string Source, byte[] Content, FatFileAttributes Attributes)> Files = new();
		public long ContentBytes;
	}

	public static IReadOnlyList<string> Compose(CompositionScript script, string outputPath, IReadOnlyDictionary<string, byte[]> injections)
	{
		var report = new List<string>();
		var layouts = new List<Layout>();

		for (var i = 0; i < script.Partitions.Count; i++)
		{
			var layout = ResolveLayout(script.Partitions[i], report, script.Partitions[i].Name == "" ? "image" : script.Partitions[i].Name);

			if (i == 0 && injections != null && script.Partitions[0].FillImage == null && script.Partitions[0].FileSystem is "fat12" or "fat16" or "fat32")
			{
				foreach (var (path, content) in injections)
				{
					var destination = CompositionScript.NormalizeDestination(path, "injection");

					if (layout.Files.Any(each => string.Equals(each.Path, destination, StringComparison.OrdinalIgnoreCase)))
						continue;

					layout.Files.Add((destination, null, content, FatFileAttributes.Archive));
					layout.ContentBytes += content.Length;
					AddParents(layout, destination);
					report.Add($"injected {destination} ({content.Length} bytes, by the image builder)");
				}
			}

			if (i == 0 && injections != null && layout.Files.Count == 0 && script.Partitions[0].FillImage != null)
				report.Add("note: caller injections were not placed - the first partition is filled from an image, not composed");

			layouts.Add(layout);
		}

		var plans = PlanSizes(script, layouts, report);
		var totalSectors = plans.TotalSectors;

		var full = Path.GetFullPath(outputPath);
		Directory.CreateDirectory(Path.GetDirectoryName(full));

		using (var stream = new FileStream(full, FileMode.Create, FileAccess.Write))
			stream.SetLength((long)totalSectors * Sector);

		if (script.Boot == BootKind.Mbr)
			WriteMbr(full, script, plans, report);
		else if (script.Boot == BootKind.Gpt)
			WriteGpt(full, script, plans, report);

		if (script.BootSectorFile != null)
		{
			// The boot code area only - the table the composer
			// just wrote keeps its bytes.
			var code = File.ReadAllBytes(script.BootSectorFile);
			var count = Math.Min(code.Length, 446);
			using var stream = new FileStream(full, FileMode.Open, FileAccess.Write);
			stream.Write(code, 0, count);
			report.Add($"boot sector: {count} bytes of boot code from {Path.GetFileName(script.BootSectorFile)}");
		}

		for (var i = 0; i < script.Partitions.Count; i++)
			BuildPartition(full, script.Partitions[i], plans.Partitions[i], layouts[i], report);

		report.Insert(0, $"image: boot={script.Boot.ToString().ToLowerInvariant()} size={(long)totalSectors * Sector} bytes ({totalSectors} sectors)");
		return report;
	}

	// --- layout resolution -------------------------------------

	private static Layout ResolveLayout(PartitionSpec partition, List<string> report, string scope)
	{
		var layout = new Layout();
		var files = new Dictionary<string, (string Source, byte[] Content, FatFileAttributes Attributes)>(StringComparer.OrdinalIgnoreCase);
		var order = new List<string>();

		void Place(string destination, string source, byte[] content)
		{
			if (files.TryGetValue(destination, out var existing))
			{
				report.Add($"override in {scope}: {destination} (was {Describe(existing)}, now {Describe((source, content, default))})");
				files[destination] = (source, content, existing.Attributes);
			}
			else
			{
				files[destination] = (source, content, FatFileAttributes.Archive);
				order.Add(destination);
			}

			AddParents(layout, destination);
		}

		static string Describe((string Source, byte[] Content, FatFileAttributes Attributes) file)
			=> file.Source != null ? Path.GetFileName(file.Source) : $"{file.Content.Length} bytes";

		foreach (var command in partition.Commands)
		{
			switch (command)
			{
				case FileCommand file:
					Place(file.Destination, file.SourcePath, null);
					break;

				case MkdirCommand mkdir:
					AddDirectory(layout, mkdir.Destination);
					break;

				case AttributeCommand attribute:
					{
						var flag = attribute.Attribute switch
						{
							"read-only" => FatFileAttributes.ReadOnly,
							"hidden" => FatFileAttributes.Hidden,
							"system" => FatFileAttributes.System,
							_ => FatFileAttributes.Archive,
						};

						if (files.TryGetValue(attribute.Destination, out var existing))
							files[attribute.Destination] = (existing.Source, existing.Content, existing.Attributes | flag);
						else
							report.Add($"note in {scope}: attribute {attribute.Attribute} names {attribute.Destination}, which no file command places - applied if a later command places it is not supported; place the file first");

						break;
					}
			}
		}

		foreach (var path in order)
		{
			var (source, content, attributes) = files[path];
			var size = content?.Length ?? new FileInfo(source).Length;
			layout.Files.Add((path, source, content, attributes));
			layout.ContentBytes += size;
		}

		return layout;
	}

	private static void AddParents(Layout layout, string destination)
	{
		var parts = destination.Split('/');
		var path = "";

		for (var i = 0; i < parts.Length - 1; i++)
		{
			path = path.Length == 0 ? parts[i] : path + "/" + parts[i];
			AddDirectory(layout, path);
		}
	}

	private static void AddDirectory(Layout layout, string path)
	{
		if (!layout.Directories.Contains(path, StringComparer.OrdinalIgnoreCase))
			layout.Directories.Add(path);
	}

	// --- sizing -------------------------------------------------

	private sealed class PartitionPlan
	{
		public long StartLba;
		public long Sectors;
		public long FittedSectors;
		public string How;
	}

	private sealed class Plans
	{
		public List<PartitionPlan> Partitions = new();
		public long TotalSectors;
	}

	private static Plans PlanSizes(CompositionScript script, List<Layout> layouts, List<string> report)
	{
		if (script.Boot == BootKind.Mbr && script.Partitions.Count > 4)
			throw new LabException("bad-image", "An MBR image holds at most 4 partitions.");

		if (script.Boot == BootKind.None && script.Partitions.Count > 1)
			throw new LabException("bad-image", "'set boot none' takes no partition blocks - its file commands compose the whole image.");

		var plans = new Plans();
		var cursor = script.Boot == BootKind.None ? 0L : AlignSectors;
		var tailReserve = script.Boot == BootKind.Gpt ? 33L : 0L;
		var restIndex = -1;

		for (var i = 0; i < script.Partitions.Count; i++)
		{
			var partition = script.Partitions[i];
			var plan = new PartitionPlan();
			plan.FittedSectors = FittedSectors(partition, layouts[i]);

			if (partition.Size is { Kind: SizeKind.Rest })
			{
				restIndex = i;
				plan.How = "rest";
			}
			else if (partition.Size is { } size)
			{
				plan.Sectors = size.Kind == SizeKind.Fixed
					? SectorsFor(size.Bytes)
					: plan.FittedSectors + AlignUp(SectorsFor(size.Bytes));
				plan.How = size.Kind == SizeKind.Fixed ? $"fixed {size.Bytes}" : $"auto +{size.Bytes}";
			}
			else
			{
				plan.Sectors = plan.FittedSectors;
				plan.How = "auto";
			}

			if (partition.FileSystem is "fat12" or "fat16" or "fat32" && plan.Sectors > 0 && plan.Sectors < plan.FittedSectors)
				throw new LabException("bad-image", $"Partition '{partition.Name}' needs about {plan.FittedSectors * Sector} bytes for its content but its size gives {plan.Sectors * Sector} - raise the size or add headroom (+amount).");

			if (partition.FillImage != null && plan.Sectors > 0 && plan.Sectors * Sector < new FileInfo(partition.FillImage).Length)
				throw new LabException("bad-image", $"Partition '{partition.Name}' is smaller than the image it is filled from.");

			plan.StartLba = partition.Offset is { } offset ? Math.Max(cursor, AlignUp(SectorsFor(offset))) : cursor;

			if (restIndex != i)
				cursor = AlignUp(plan.StartLba + Math.Max(plan.Sectors, 0));

			plans.Partitions.Add(plan);
		}

		long total;

		if (script.ImageSize is { Kind: SizeKind.Fixed } fixedSize)
		{
			total = SectorsFor(fixedSize.Bytes);
		}
		else
		{
			var extra = script.ImageSize?.Bytes ?? 0;
			var end = plans.Partitions.Count == 0 ? cursor : plans.Partitions.Max(each => each.StartLba + Math.Max(each.Sectors, 0));
			total = end + tailReserve + AlignUp(SectorsFor(extra));

			if (restIndex >= 0 && extra == 0 && script.ImageSize == null)
				throw new LabException("bad-image", $"Partition '{script.Partitions[restIndex].Name}' is sized 'rest' but the image size is auto - give the image a size (fixed, or +headroom for the rest partition to absorb).");
		}

		if (restIndex >= 0)
		{
			var plan = plans.Partitions[restIndex];
			plan.Sectors = total - tailReserve - plan.StartLba;

			if (plan.Sectors < plan.FittedSectors)
				throw new LabException("bad-image", $"Partition '{script.Partitions[restIndex].Name}' is 'rest' but only {Math.Max(plan.Sectors, 0) * Sector} bytes remain in the image - less than its content needs.");

			plan.How = $"rest ({plan.Sectors * Sector} bytes)";
		}

		var lastEnd = plans.Partitions.Count == 0 ? 0 : plans.Partitions.Max(each => each.StartLba + each.Sectors);

		if (lastEnd > total - tailReserve)
			throw new LabException("bad-image", $"The partitions end at byte {lastEnd * Sector} but the image size leaves only {(total - tailReserve) * Sector} - raise the image size.");

		plans.TotalSectors = total;

		for (var i = 0; i < script.Partitions.Count; i++)
			report.Add($"partition {DisplayName(script.Partitions[i])}: lba {plans.Partitions[i].StartLba}..{plans.Partitions[i].StartLba + plans.Partitions[i].Sectors - 1}, {plans.Partitions[i].Sectors * Sector} bytes ({plans.Partitions[i].How}), filesystem {script.Partitions[i].FileSystem}");

		return plans;
	}

	private static string DisplayName(PartitionSpec partition) => partition.Name == "" ? "(whole image)" : partition.Name;

	private static long SectorsFor(long bytes) => (bytes + Sector - 1) / Sector;

	private static long AlignUp(long sectors) => (sectors + AlignSectors - 1) / AlignSectors * AlignSectors;

	// The sectors a FAT partition needs for its content: file
	// bytes in clusters, plus the format's own overhead, using
	// the file system's own geometry answers.
	private static long FittedSectors(PartitionSpec partition, Layout layout)
	{
		if (partition.FillImage != null)
			return SectorsFor(new FileInfo(partition.FillImage).Length);

		if (partition.FileSystem is "none" or "swap")
			return 0;

		var type = partition.FileSystem switch
		{
			"fat12" => FatType.FAT12,
			"fat16" => FatType.FAT16,
			_ => FatType.FAT32,
		};
		var guess = type switch
		{
			FatType.FAT32 => 69632L,
			FatType.FAT16 => 16384L,
			_ => 2880L,
		};
		var floor = guess;

		for (var iteration = 0; iteration < 12; iteration++)
		{
			if (!FatFileSystem.TryGetFormatGeometry(type, (uint)Math.Min(guess, uint.MaxValue), out var sectorsPerCluster, out var sectorsPerFat, out _))
			{
				guess *= 2;
				continue;
			}

			var clusterBytes = (long)sectorsPerCluster * Sector;
			var contentClusters = (layout.ContentBytes + clusterBytes - 1) / clusterBytes + layout.Files.Count + layout.Directories.Count + 8;
			var overhead = (type == FatType.FAT32 ? 32 : 1) + 2L * sectorsPerFat + (type == FatType.FAT32 ? 0 : 32);
			var needed = overhead + contentClusters * sectorsPerCluster;

			// The fitted size is what the content needs, not
			// the guess that happened to satisfy the geometry -
			// the geometry at the needed size is re-checked by
			// the format itself when the partition is built.
			if (needed <= guess)
				return Math.Max(needed, floor);

			guess = needed;
		}

		throw new LabException("bad-image", $"Partition '{partition.Name}': could not find a {partition.FileSystem} geometry that fits {layout.ContentBytes} bytes of content.");
	}

	// --- tables --------------------------------------------------

	private static void WriteMbr(string imagePath, CompositionScript script, Plans plans, List<string> report)
	{
		var sector = new byte[Sector];

		for (var i = 0; i < script.Partitions.Count; i++)
		{
			var at = 446 + i * 16;
			sector[at] = script.Partitions[i].Bootable ? (byte)0x80 : (byte)0x00;
			sector[at + 1] = 0xFE; sector[at + 2] = 0xFF; sector[at + 3] = 0xFF;
			sector[at + 4] = MbrType(script.Partitions[i]);
			sector[at + 5] = 0xFE; sector[at + 6] = 0xFF; sector[at + 7] = 0xFF;
			WriteU32(sector, at + 8, (uint)plans.Partitions[i].StartLba);
			WriteU32(sector, at + 12, (uint)plans.Partitions[i].Sectors);
		}

		sector[510] = 0x55;
		sector[511] = 0xAA;

		using var stream = new FileStream(imagePath, FileMode.Open, FileAccess.Write);
		stream.Write(sector, 0, Sector);
	}

	private static byte MbrType(PartitionSpec partition)
	{
		if (partition.Type != null)
		{
			if (partition.Type.StartsWith("0x") && byte.TryParse(partition.Type[2..], System.Globalization.NumberStyles.HexNumber, null, out var raw))
				return raw;

			return partition.Type.ToLowerInvariant() switch
			{
				"esp" => 0xEF,
				"swap" => 0x82,
				_ => 0x0C,
			};
		}

		return partition.FileSystem switch
		{
			"fat12" => 0x01,
			"fat16" => 0x06,
			"swap" => 0x82,
			_ => 0x0C,
		};
	}

	private static readonly Guid EspGuid = new("C12A7328-F81F-11D2-BA4B-00A0C93EC93B");
	private static readonly Guid BasicDataGuid = new("EBD0A0A2-B9E5-4433-87C0-68B6B72699C7");
	private static readonly Guid SwapGuid = new("0657FD6D-A4AB-43C4-84E5-0933C84B4F4F");

	private static Guid GptType(PartitionSpec partition)
	{
		if (partition.Type != null)
		{
			if (Guid.TryParse(partition.Type, out var raw))
				return raw;

			return partition.Type.ToLowerInvariant() switch
			{
				"esp" => EspGuid,
				"swap" => SwapGuid,
				_ => BasicDataGuid,
			};
		}

		return partition.FileSystem == "swap" ? SwapGuid : BasicDataGuid;
	}

	private static void WriteGpt(string imagePath, CompositionScript script, Plans plans, List<string> report)
	{
		var total = plans.TotalSectors;
		var entries = new byte[128 * 128];

		for (var i = 0; i < script.Partitions.Count; i++)
		{
			var at = i * 128;
			GptType(script.Partitions[i]).ToByteArray().CopyTo(entries, at);
			Guid.NewGuid().ToByteArray().CopyTo(entries, at + 16);
			WriteU64(entries, at + 32, (ulong)plans.Partitions[i].StartLba);
			WriteU64(entries, at + 40, (ulong)(plans.Partitions[i].StartLba + plans.Partitions[i].Sectors - 1));
			WriteU64(entries, at + 48, script.Partitions[i].Bootable ? 4UL : 0UL);
			var name = Encoding.Unicode.GetBytes(DisplayName(script.Partitions[i]));
			Array.Copy(name, 0, entries, at + 56, Math.Min(name.Length, 72));
		}

		var entriesCrc = Crc32(entries);

		byte[] Header(long myLba, long backupLba, long entriesLba)
		{
			var header = new byte[Sector];
			Encoding.ASCII.GetBytes("EFI PART").CopyTo(header, 0);
			WriteU32(header, 8, 0x00010000);
			WriteU32(header, 12, 92);
			WriteU64(header, 24, (ulong)myLba);
			WriteU64(header, 32, (ulong)backupLba);
			WriteU64(header, 40, 34);
			WriteU64(header, 48, (ulong)(total - 34));
			Guid.NewGuid().ToByteArray().CopyTo(header, 56);
			WriteU64(header, 72, (ulong)entriesLba);
			WriteU32(header, 80, 128);
			WriteU32(header, 84, 128);
			WriteU32(header, 88, entriesCrc);
			WriteU32(header, 16, Crc32(header.AsSpan(0, 92)));
			return header;
		}

		using var stream = new FileStream(imagePath, FileMode.Open, FileAccess.Write);

		// Protective MBR
		var protective = new byte[Sector];
		protective[446 + 4] = 0xEE;
		WriteU32(protective, 446 + 8, 1);
		WriteU32(protective, 446 + 12, (uint)Math.Min(total - 1, 0xFFFFFFFF));
		protective[510] = 0x55;
		protective[511] = 0xAA;
		stream.Write(protective, 0, Sector);

		stream.Seek(Sector, SeekOrigin.Begin);
		stream.Write(Header(1, total - 1, 2), 0, Sector);
		stream.Write(entries, 0, entries.Length);

		stream.Seek((total - 33) * Sector, SeekOrigin.Begin);
		stream.Write(entries, 0, entries.Length);
		stream.Write(Header(total - 1, 1, total - 33), 0, Sector);
	}

	private static uint Crc32(ReadOnlySpan<byte> data)
	{
		var crc = 0xFFFFFFFFu;

		foreach (var b in data)
		{
			crc ^= b;
			for (var bit = 0; bit < 8; bit++)
				crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
		}

		return ~crc;
	}

	private static void WriteU32(byte[] buffer, int at, uint value) => BitConverter.GetBytes(value).CopyTo(buffer, at);

	private static void WriteU64(byte[] buffer, int at, ulong value) => BitConverter.GetBytes(value).CopyTo(buffer, at);

	// --- partition construction -----------------------------------

	private static void BuildPartition(string imagePath, PartitionSpec partition, PartitionPlan plan, Layout layout, List<string> report)
	{
		if (partition.FileSystem is "none" or "swap")
			return;

		if (partition.FillImage != null)
		{
			using var source = new FileStream(partition.FillImage, FileMode.Open, FileAccess.Read);
			using var target = new FileStream(imagePath, FileMode.Open, FileAccess.Write);
			target.Seek(plan.StartLba * Sector, SeekOrigin.Begin);
			source.CopyTo(target);
			report.Add($"partition {DisplayName(partition)}: filled from {Path.GetFileName(partition.FillImage)}");
			return;
		}

		using var disk = new BlockFileStreamDriver(imagePath);
		var diskDevice = new FrameworkDevice { DeviceDriver = disk };
		disk.Setup(diskDevice);
		disk.Initialize();
		disk.Start();

		var partitionDriver = new PartitionDeviceDriver();
		var device = new FrameworkDevice
		{
			Configuration = new DiskPartitionConfiguration
			{
				Index = 0,
				ReadOnly = false,
				StartLBA = (uint)plan.StartLba,
				TotalBlocks = (uint)plan.Sectors,
			},
			DeviceDriver = partitionDriver,
			Parent = diskDevice,
		};
		partitionDriver.Setup(device);
		partitionDriver.Initialize();
		partitionDriver.Start();

		var fat = new FatFileSystem(partitionDriver);
		var type = partition.FileSystem switch
		{
			"fat12" => FatType.FAT12,
			"fat16" => FatType.FAT16,
			_ => FatType.FAT32,
		};

		if (!fat.Format(new FatSettings
		{
			FATType = type,
			FloppyMedia = false,
			VolumeLabel = partition.Label,
			SerialID = new byte[] { 0x4D, 0x4F, 0x53, 0x41 },
			SectorsPerTrack = 63,
			NumberOfHeads = 255,
			HiddenSectors = (uint)plan.StartLba,
			OSBootCode = null,
		}))
			throw new LabException("bad-image", $"Partition '{partition.Name}': the {partition.FileSystem} format refused the partition's geometry.");

		if (type != FatType.FAT32)
			fat.SetVolumeName(partition.Label);

		var clusters = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase) { [""] = 0 };

		foreach (var directory in layout.Directories.OrderBy(each => each.Count(c => c == '/')))
		{
			var parent = ParentOf(directory);
			var location = fat.CreateDirectory(NameOf(directory), clusters[parent]);
			clusters[directory] = location.FirstCluster;
		}

		foreach (var (path, source, content, attributes) in layout.Files)
		{
			var location = fat.CreateFile(NameOf(path), attributes, clusters[ParentOf(path)]);
			using var stream = new FatFileStream(fat, location);

			if (content != null)
			{
				stream.Write(content, 0, content.Length);
			}
			else
			{
				using var file = new FileStream(source, FileMode.Open, FileAccess.Read);
				var buffer = new byte[64 * 1024];
				int read;
				while ((read = file.Read(buffer, 0, buffer.Length)) > 0)
					stream.Write(buffer, 0, read);
			}

			stream.Flush();
		}

		report.Add($"partition {DisplayName(partition)}: {layout.Files.Count} files, {layout.Directories.Count} folders composed");
	}

	private static string ParentOf(string path)
	{
		var at = path.LastIndexOf('/');

		return at < 0 ? "" : path[..at];
	}

	private static string NameOf(string path)
	{
		var at = path.LastIndexOf('/');

		return at < 0 ? path : path[(at + 1)..];
	}
}
