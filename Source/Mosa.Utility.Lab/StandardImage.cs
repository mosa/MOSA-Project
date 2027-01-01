// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Text;
using Mosa.Compiler.Common;
using Mosa.Utility.BootImage;

namespace Mosa.Utility.Lab;

// The standard composition (spec 13.3, initial integration):
// what the image builder does with a bare kernel and no
// further instruction. The assumptions, all Phil's: the input
// is mosa.bin, there are no additional files, and the
// structure is the standard one - size auto, FAT32, the
// builder's usual layout. The lab injects the other files
// boot needs (the Limine binaries, its own limine.conf) and
// the static system content (TEST.TXT - the system package is
// static files, and for a long time). Packages - a kernel
// package from the compiler, a real system package - replace
// these assumptions when they arrive; until then this is the
// whole composition story, deliberately.
public static class StandardImage
{
	// A bare kernel: a file named mosa.bin with no manifest
	// beside it. Anything else without a manifest is an error,
	// as before - the standard path is narrow on purpose.
	public static bool IsBareKernel(string imagePath, string manifestPath)
		=> manifestPath == null
			&& File.Exists(imagePath)
			&& string.Equals(Path.GetFileName(imagePath), "mosa.bin", StringComparison.OrdinalIgnoreCase)
			&& !File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(imagePath)), ImageManifest.FileName));

	public static DeviceImage ComposeAndFile(string deviceFolder, string kernelPath, string devicePlatform, string deviceFirmware = null)
	{
		var platform = devicePlatform ?? "x64";

		if (platform == "riscv64")
			throw new LabException("bad-image", "There is no riscv64 bootloader to compose a disk from; file the kernel with a manifest and set qemu-boot=kernel.");

		var identity = new ImageManifest("mosa", platform, "Default", "", "image", "mosa.img", Array.Empty<ImageManifest.FileEntry>()) { KernelFile = "kernel.bin" };
		var uefi = platform == "arm64"
			|| platform == "x64" && string.Equals(deviceFirmware, "uefi", StringComparison.OrdinalIgnoreCase);
		var kernelBytes = new FileInfo(kernelPath).Length;

		var folder = DeviceImage.ImageFolder(deviceFolder);
		var staging = folder + ".new";

		if (Directory.Exists(staging))
			Directory.Delete(staging, true);

		Directory.CreateDirectory(staging);

		// The kernel enters the image under the name the boot
		// configuration expects, whatever its source file is
		// called on the lab's disk.
		var kernelCopy = Path.Combine(staging, "kernel.bin");
		File.Copy(kernelPath, kernelCopy);

		var limine = LimineConfig.Generate(identity, new LimineOptions("0.0.0.0", 0, null, "kernel.bin", null));

		var includes = new List<IncludeFile>
		{
			new IncludeFile(kernelCopy),
			new IncludeFile("limine.conf", Encoding.UTF8.GetBytes(limine)),
			new IncludeFile("TEST.TXT", Encoding.ASCII.GetBytes("This is a test file.")),
		};

		if (uefi)
		{
			includes.Add(new IncludeFile("EFI\\BOOT\\BOOTX64.EFI", Resource(platform == "x64" ? "Limine.BOOTX64.EFI" : "Pxe.BOOTX64.EFI")));
		}
		else
		{
			includes.Add(new IncludeFile("limine-bios.sys", Resource("Limine.limine-bios.sys")));
		}

		// Size auto, the standard way: the FAT32 floor, or the
		// kernel plus working room, whichever is larger.
		var blocks = Math.Max(69632, (kernelBytes + 8 * 1024 * 1024 + 511) / 512);

		Generator.Create(new BootImageOptions
		{
			DiskImageFileName = Path.Combine(staging, "mosa.img"),
			ImageFirmware = uefi ? ImageFirmware.Uefi : ImageFirmware.Bios,
			FileSystem = Mosa.Utility.BootImage.FileSystem.FAT32,
			VolumeLabel = "MOSA",
			BlockCount = (uint)blocks,
			RootLongFileNames = true,
			LimineV12Bios = !uefi,
			IncludeFiles = includes,
		});

		File.Delete(kernelCopy);
		identity.Save(Path.Combine(staging, ImageManifest.FileName));

		LabHome.ReplaceFolder(staging, folder);

		return DeviceImage.Load(deviceFolder);
	}

	internal static byte[] Resource(string logicalName)
	{
		using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(logicalName)
			?? throw new LabException("internal", $"The lab's embedded boot resource {logicalName} is missing.");
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return memory.ToArray();
	}
}
