// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Mosa.Utility.BootImage;
using FrameworkDevice = Mosa.DeviceSystem.Framework.Device;

namespace Mosa.Utility.Lab;

// Spec 13.2 step 3: the lab's generated limine.conf goes
// INSIDE the instance copy's disk image, replacing the one the
// builder put there - the filed image is never touched, and
// the instance copy differs from it only by this file (the
// run record's name+size verification covers the rest). The
// MOSA FAT stack does the work, the same code the builder
// writes images with: mount the copy's partition and update
// the existing entry, preserving any VFAT long filename.
//
// Layouts, matching what the builder produces: an MBR image
// (partition 0), a GPT image (protective MBR, first GPT
// entry), or a superfloppy (the file system at LBA 0).
internal static class DiskImageLimine
{
	public static bool TryEmbed(string imagePath, string limineText, out string note)
	{
		try
		{
			using var disk = new BlockFileStreamDriver(imagePath);
			var diskDevice = new FrameworkDevice { DeviceDriver = disk };
			disk.Setup(diskDevice);
			disk.Initialize();
			disk.Start();

			var (startLba, totalBlocks) = FindPartition(disk);

			var partition = new PartitionDeviceDriver();
			var configuration = new DiskPartitionConfiguration
			{
				Index = 0,
				ReadOnly = false,
				StartLBA = startLba,
				TotalBlocks = totalBlocks,
			};
			var device = new FrameworkDevice { Configuration = configuration, DeviceDriver = partition, Parent = diskDevice };
			partition.Setup(device);
			partition.Initialize();
			partition.Start();

			var fat = new FatFileSystem(partition);
			var configName = LimineConfig.FileNameFor(limineText);
			var location = configName == LimineConfig.FileName ? FatLongNameLookup.FindLimineConfig(fat, partition) : new FatFileLocation();

			if (!location.IsValid)
				location = fat.FindEntry(configName);

			if (!location.IsValid)
				location = fat.CreateFile(configName, FatFileAttributes.Archive);

			if (!location.IsValid)
				throw new IOException("Unable to create the Limine configuration file.");

			var bytes = Encoding.UTF8.GetBytes(limineText);

			using (var stream = new FatFileStream(fat, location))
			{
				stream.SetLength(0);
				stream.Write(bytes, 0, bytes.Length);
				stream.Flush();
			}

			note = null;
			return true;
		}
		catch (Exception exception)
		{
			note = exception.Message;
			return false;
		}
	}

	private static (uint StartLba, uint TotalBlocks) FindPartition(BlockFileStreamDriver disk)
	{
		var total = checked((uint)disk.TotalBlocks);
		var mbr = new MasterBootBlock(disk);
		var first = mbr.Partitions[0];

		if (first.PartitionType == PartitionType.GPT)
		{
			// Protective MBR: the real layout is in the GPT
			// header (LBA 1) and its first entry.
			var header = new byte[512];
			disk.ReadBlock(1, 1, header);

			if (Encoding.ASCII.GetString(header, 0, 8) != "EFI PART")
				throw new InvalidOperationException("The image has a GPT protective MBR but no GPT header.");

			var entriesLba = BitConverter.ToUInt64(header, 72);
			var entrySize = BitConverter.ToUInt32(header, 84);
			var entry = new byte[512];
			disk.ReadBlock(checked((uint)entriesLba), 1, entry);
			var firstLba = BitConverter.ToUInt64(entry, 32);
			var lastLba = BitConverter.ToUInt64(entry, 40);

			if (firstLba == 0 || lastLba < firstLba)
				throw new InvalidOperationException("The image's GPT has no first partition.");

			return (checked((uint)firstLba), checked((uint)(lastLba - firstLba + 1)));
		}

		if (first.StartLBA > 0 && first.TotalBlocks > 0)
			return (checked((uint)first.StartLBA), checked((uint)first.TotalBlocks));

		// No partition table: the file system starts at LBA 0.
		return (0, total);
	}
}
