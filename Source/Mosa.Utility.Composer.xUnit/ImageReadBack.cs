// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Mosa.Utility.Composer.Image;
using Xunit;
using FrameworkDevice = Mosa.DeviceSystem.Framework.Device;

namespace Mosa.Utility.Composer.xUnit;

/// <summary>
/// Reads a built image back with the filesystem tools: mounts the
/// image stream through a stream disk driver and a partition device,
/// and reads files out of the FAT filesystem by path.
/// </summary>
internal sealed class ImageReadBack : IDisposable
{
	private readonly StreamDiskDriver driver;
	private readonly FatFileSystem fat;

	private ImageReadBack(StreamDiskDriver driver, FatFileSystem fat, ulong partitionStartLba)
	{
		this.driver = driver;
		this.fat = fat;
		PartitionStartLba = partitionStartLba;
	}

	public ulong PartitionStartLba { get; }

	public string VolumeLabel => fat.VolumeLabel;

	public static ImageReadBack Open(Stream image)
	{
		image.Seek(0, SeekOrigin.Begin);
		var totalBlocks = (ulong)(image.Length / 512);
		var driver = new StreamDiskDriver(image, totalBlocks);
		var diskDevice = new FrameworkDevice { DeviceDriver = driver };
		driver.Setup(diskDevice);
		driver.Initialize();
		driver.Start();

		ulong startLba;
		ulong blocks;

		var header = driver.ReadBlock(1, 1);
		if (Encoding.ASCII.GetString(header, 0, 8) == "EFI PART")
		{
			var entries = driver.ReadBlock(2, 1);
			startLba = BitConverter.ToUInt64(entries, 32);
			var lastLba = BitConverter.ToUInt64(entries, 40);
			blocks = lastLba - startLba + 1;
		}
		else
		{
			var mbr = new MasterBootBlock(driver);
			Assert.True(mbr.Partitions[0].TotalBlocks > 0, "The MBR has no first partition.");
			startLba = mbr.Partitions[0].StartLBA;
			blocks = mbr.Partitions[0].TotalBlocks;
		}

		var partitionDriver = new PartitionDeviceDriver();
		var device = new FrameworkDevice
		{
			Configuration = new DiskPartitionConfiguration
			{
				Index = 0,
				ReadOnly = true,
				StartLBA = startLba,
				TotalBlocks = blocks
			},
			DeviceDriver = partitionDriver,
			Parent = diskDevice
		};

		partitionDriver.Setup(device);
		partitionDriver.Initialize();
		partitionDriver.Start();

		return new ImageReadBack(driver, new FatFileSystem(partitionDriver), startLba);
	}

	public bool Exists(string path) => Find(path) != null;

	public byte[] ReadFile(string path)
	{
		var location = Find(path) ?? throw new FileNotFoundException($"'{path}' is not in the image.");

		using var stream = new FatFileStream(fat, location);
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return memory.ToArray();
	}

	private FatFileLocation Find(string path)
	{
		var segments = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
		FatFileLocation location = null;
		var directoryCluster = 0u; // 0 = root, for the first lookup

		for (var index = 0; index < segments.Length; index++)
		{
			location = index == 0
				? fat.FindEntry(segments[index])
				: FindInDirectory(directoryCluster, segments[index]);

			if (location == null || !location.IsValid)
				return null;

			directoryCluster = location.FirstCluster;
		}

		return location;
	}

	private FatFileLocation FindInDirectory(uint directoryCluster, string name)
	{
		var wanted = ToShortName(name);
		var cluster = directoryCluster;

		while (cluster >= 2 && cluster < 0x0FFFFFF8)
		{
			var data = fat.ReadCluster(cluster);
			var firstSector = fat.GetSectorByCluster(cluster);

			for (var offset = 0; offset + 32 <= data.Length; offset += 32)
			{
				var first = data[offset];
				if (first == 0x00)
					return null;
				if (first == 0xE5 || data[offset + 11] == 0x0F)
					continue;

				var entryName = Encoding.ASCII.GetString(data, offset, 11);
				if (!string.Equals(entryName, wanted, StringComparison.OrdinalIgnoreCase))
					continue;

				return new FatFileLocation
				{
					IsValid = true,
					FirstCluster = (uint)(data[offset + 26] | (data[offset + 27] << 8) | (data[offset + 20] << 16) | (data[offset + 21] << 24)),
					DirectorySector = firstSector + (uint)(offset / 512),
					DirectorySectorIndex = (uint)(offset % 512 / 32)
				};
			}

			cluster = fat.GetNextCluster(cluster);
		}

		return null;
	}

	private static string ToShortName(string name)
	{
		name = name.Trim().ToUpperInvariant();
		var dot = name.LastIndexOf('.');
		var baseName = dot >= 0 ? name[..dot] : name;
		var extension = dot >= 0 ? name[(dot + 1)..] : string.Empty;

		if (baseName.Length == 0)
			baseName = "FILE";
		if (baseName.Length > 8)
			baseName = baseName[..8];
		if (extension.Length > 3)
			extension = extension[..3];

		return baseName.PadRight(8) + extension.PadRight(3);
	}

	public void Dispose() => driver.Dispose();
}
