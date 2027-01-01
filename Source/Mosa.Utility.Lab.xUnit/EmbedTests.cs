// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Compiler.Common;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Mosa.Utility.BootImage;
using Xunit;
using FrameworkDevice = Mosa.DeviceSystem.Framework.Device;

namespace Mosa.Utility.Lab.xUnit;

// Spec 13.2 step 3, against a real builder-made image: staging
// embeds the lab's limine.conf inside the instance copy; the
// filed image keeps the builder's original.
public class EmbedTests
{
	[Fact]
	public void StageEmbedsTheLabConfigAndLeavesTheFiledImagePristine()
	{
		var folder = Path.Combine(Path.GetTempPath(), "MosaLabEmbed-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);

		try
		{
			var kernel = Path.Combine(folder, "kernel.bin");
			var config = Path.Combine(folder, "limine.conf");
			File.WriteAllBytes(kernel, Encoding.ASCII.GetBytes("KERNELBYTES"));
			File.WriteAllBytes(config, Encoding.ASCII.GetBytes("ORIGINAL-CONFIG"));

			var image = Path.Combine(folder, "mosa.img");
			Generator.Create(new BootImageOptions
			{
				DiskImageFileName = image,
				ImageFirmware = ImageFirmware.Bios,
				FileSystem = Mosa.Utility.BootImage.FileSystem.FAT32,
				VolumeLabel = "MOSA",
				BlockCount = 69632,
				IncludeFiles = new List<IncludeFile> { new IncludeFile(kernel), new IncludeFile(config) },
			});

			var manifest = Path.Combine(folder, "manifest.txt");
			File.WriteAllText(manifest, "name=TestOS\nplatform=x64\nprofile=Raw\nbuild=g1\nform=image\nartifact=mosa.img\n");

			var home = Path.Combine(folder, "home");
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-e", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			lab.FileImage("qemu-e", image, manifest);
			lab.Stage("qemu-e");

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-e"));
			var instanceConfig = ReadConfig(Path.Combine(deviceFolder, "instance", "mosa.img"));
			var filedConfig = ReadConfig(Path.Combine(deviceFolder, "image", "mosa.img"));

			Assert.Contains("lab-port=", instanceConfig);
			Assert.Equal("ORIGINAL-CONFIG", filedConfig);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	internal static string ReadConfig(string path)
	{
		using var disk = new BlockFileStreamDriver(path);
		var diskDevice = new FrameworkDevice { DeviceDriver = disk };
		disk.Setup(diskDevice);
		disk.Initialize();
		disk.Start();

		var mbr = new MasterBootBlock(disk);
		var partition = new PartitionDeviceDriver();
		var device = new FrameworkDevice
		{
			Configuration = new DiskPartitionConfiguration
			{
				Index = 0,
				ReadOnly = true,
				StartLBA = (uint)mbr.Partitions[0].StartLBA,
				TotalBlocks = (uint)mbr.Partitions[0].TotalBlocks,
			},
			DeviceDriver = partition,
			Parent = diskDevice,
		};
		partition.Setup(device);
		partition.Initialize();
		partition.Start();

		var fat = new FatFileSystem(partition);
		var entry = FatLongNameLookup.FindLimineConfig(fat, partition);

		if (!entry.IsValid)
			entry = fat.FindEntry("limine.conf");

		Assert.True(entry.IsValid);
		using var stream = new FatFileStream(fat, entry);
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return Encoding.UTF8.GetString(memory.ToArray());
	}
}
