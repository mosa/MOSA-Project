// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Mosa.Utility.Composer;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ComposerIntegrationTests
{
	private static string NewRoot()
	{
		var root = Path.GetFullPath("MosaLabComposer-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		return root;
	}

	private static byte[] ElfKernel(ushort machine)
	{
		var bytes = new byte[2048];
		bytes[0] = 0x7f;
		bytes[1] = (byte)'E';
		bytes[2] = (byte)'L';
		bytes[3] = (byte)'F';
		bytes[4] = 2;
		bytes[5] = 1;
		BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(18, 2), machine);
		return bytes;
	}

	private static string WriteSystemPackage(string root, string fileName = "input.any")
	{
		var path = Path.Combine(root, fileName);
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
		var spec = archive.CreateEntry("package-specification.txt");
		using (var writer = new StreamWriter(spec.Open(), new UTF8Encoding(false)))
			writer.Write("kernel=kernel.bin\nplatform=x64\nfile kernel.bin\nfile limine-bios.sys\nfile bootcode.bin\nbootcode=bootcode.bin\n");
		WriteEntry(archive, "kernel.bin", ElfKernel(62));
		WriteEntry(archive, "limine-bios.sys", new byte[256]);
		WriteEntry(archive, "bootcode.bin", new byte[440]);
		return path;
	}

	private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
	{
		var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
		using var stream = entry.Open();
		stream.Write(bytes);
	}

	[Fact]
	public void FilingLooseKernelStoresComposerSystemPackageWithoutBuildingImage()
	{
		var root = NewRoot();
		var home = Path.Combine(root, "home");
		var kernel = Path.Combine(root, "anything.bin");
		File.WriteAllBytes(kernel, ElfKernel(62));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64", ["qemu-boot"] = "kernel" });
			lab.FileKernel("vm", kernel);

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("vm"));
			var packagePath = Path.Combine(deviceFolder, "image", "package.zip");
			Assert.True(File.Exists(packagePath));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "anything.bin")));
			using var package = new ZipVirtualPackage(packagePath);
			var specification = VirtualContainer.FromManifestText(package.ReadSpecificationText());
			Assert.Equal("anything.bin", specification.GetValue("kernel"));
			Assert.Equal("x64", specification.GetValue("platform"));
			Assert.Null(specification.GetValue("image"));
			Assert.NotNull(package.ResolveFile("TEST.TXT"));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void DriveBootCompositionFailureFilesErrorPackageAndDoesNotStage()
	{
		var root = NewRoot();
		var home = Path.Combine(root, "home");
		var kernel = Path.Combine(root, "kernel.bin");
		File.WriteAllBytes(kernel, ElfKernel(62));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			lab.FileKernel("vm", kernel);
			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("vm"));
			var originalPackage = File.ReadAllBytes(Path.Combine(deviceFolder, "image", "package.zip"));
			var error = Assert.Throws<LabException>(() => lab.Stage("vm"));

			Assert.Equal("bad-image", error.Code);
			Assert.Contains("bootloader", error.Message, StringComparison.OrdinalIgnoreCase);
			Assert.Empty(Directory.GetDirectories(home, "instance", SearchOption.AllDirectories));
			Assert.Equal(originalPackage, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "package.zip")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification.txt")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "error.txt")));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "kernel.bin")));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "image.img")));

			lab.Config("vm", new Dictionary<string, string> { ["qemu-boot"] = "kernel" });
			lab.Stage("vm");
			Assert.Equal(originalPackage, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "package.zip")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "image.img")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "instance", DeviceImage.LooseKernelName)));
			lab.Stage("vm");
			Assert.Equal(originalPackage, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "package.zip")));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "error.txt")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void PxeCompositionNeedsNoOnImageBootloaderAndStagesKernelFromThePackageImage()
	{
		var root = NewRoot();
		var deviceFolder = Path.Combine(root, "device");
		var kernel = Path.Combine(root, "arbitrary.kernel");
		Directory.CreateDirectory(deviceFolder);
		File.WriteAllBytes(kernel, ElfKernel(62));

		try
		{
			ComposerIntegration.FileKernel(deviceFolder, kernel);
			var config = "timeout: 0\n/MOSA\n    protocol: limine\n    path: boot():/mosa.bin\n    cmdline: lab-ip=192.0.2.4 lab-port=2345 lab-token=run-token\n";
			var image = ComposerIntegration.ComposeForStage(deviceFolder, "x64", "bios", false, config);
			Assert.False(image.IsComposerPackage);
			Assert.False(image.IsPackageImage);
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", image.ArtifactName)));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification.txt")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification-1.txt")));
			using (var sourcePackage = new ZipVirtualPackage(Path.Combine(deviceFolder, "image", "package.zip")))
				Assert.Null(VirtualContainer.FromManifestText(sourcePackage.ReadSpecificationText()).GetValue("image"));

			var disk = File.ReadAllBytes(Path.Combine(deviceFolder, "image", image.ArtifactName));
			Assert.Contains(Encoding.UTF8.GetBytes("lab-ip=192.0.2.4 lab-port=2345 lab-token=run-token"), disk);
			var instance = image.Stage(deviceFolder, "runtime limine config", persistLimineConfig: false);
			Assert.True(File.Exists(Path.Combine(instance.Folder, DeviceImage.LooseKernelName)));
			Assert.False(File.Exists(Path.Combine(instance.Folder, image.ArtifactName)));
			Assert.Equal(ElfKernel(62), File.ReadAllBytes(Path.Combine(instance.Folder, DeviceImage.LooseKernelName)));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void PackageDetectionUsesTheRootSpecificationRatherThanTheExtension()
	{
		var root = NewRoot();
		var deviceFolder = Path.Combine(root, "device");
		Directory.CreateDirectory(deviceFolder);
		var packagePath = WriteSystemPackage(root);

		try
		{
			var filed = ComposerIntegration.FileInto(deviceFolder, packagePath, null, "x64", "bios");
			Assert.True(filed.IsComposerPackage);
			Assert.False(filed.IsPackageImage);
			Assert.Equal("x64", filed.Manifest.Platform);
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package.zip")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void PackageCommandWritesReadbackSpecificationForComposedImage()
	{
		var root = NewRoot();
		var home = Path.Combine(root, "home");
		var systemPackage = WriteSystemPackage(root);

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			lab.Stage("vm", systemPackage);
			var packageName = lab.PackageImage("vm");

			Assert.Equal("image.zip", packageName);
			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("vm"));
			using (var readback = new ZipVirtualPackage(Path.Combine(deviceFolder, packageName)))
			{
				var specification = VirtualContainer.FromManifestText(readback.ReadSpecificationText());
				Assert.Equal("image.img", specification.GetValue("image"));
				Assert.Equal("KERNEL.BIN", specification.GetValue("kernel"));
				Assert.Equal("x64", specification.GetValue("platform"));
				Assert.Equal("gpt", specification.GetValue("disktype"));
				Assert.Equal("boot", specification.GetValue("partition-name-0"));
				Assert.NotNull(readback.ResolveFile("image.img"));
			}
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification.txt")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification-1.txt")));
			Assert.Equal(File.ReadAllBytes(Path.Combine(deviceFolder, "image", "image.img")), File.ReadAllBytes(Path.Combine(deviceFolder, "instance", "image.img")));
			var download = Path.Combine(root, "download");
			Assert.Equal("image-x64-Default", lab.DownloadImage("vm", download));
			Assert.True(File.Exists(Path.Combine(download, "image.zip")));

			lab.Register("vm-image", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64", ["qemu-boot"] = "kernel" });
			lab.FileImage("vm-image", Path.Combine(deviceFolder, packageName));
			lab.Stage("vm-image");
			var secondFolder = Directory.GetDirectories(home).Single(each => each.Contains("vm-image"));
			Assert.Equal(ElfKernel(62), File.ReadAllBytes(Path.Combine(secondFolder, "instance", DeviceImage.LooseKernelName)));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void SuppliedPlatformMismatchWarnsForKernelsAndPackagesWithoutOverridingDetectedPlatform()
	{
		var root = NewRoot();
		var home = Path.Combine(root, "home");
		var kernel = Path.Combine(root, "kernel.bin");
		var package = WriteSystemPackage(root);
		File.WriteAllBytes(kernel, ElfKernel(62));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64", ["qemu-boot"] = "kernel" });

			var kernelReply = lab.Execute($"file device=vm kernel={Channel.Quote(kernel)} platform=x86");
			Assert.Contains(kernelReply, line => line.StartsWith("# warning ") && line.Contains("kernel ELF platform 'x64'", StringComparison.OrdinalIgnoreCase));
			var packageReply = lab.Execute($"file device=vm image={Channel.Quote(package)} platform=x86");
			Assert.Contains(packageReply, line => line.StartsWith("# warning ") && line.Contains("detected platform 'x64'", StringComparison.OrdinalIgnoreCase));

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("vm"));
			using (var stored = new ZipVirtualPackage(Path.Combine(deviceFolder, "image", "package.zip")))
				Assert.Equal("x64", VirtualContainer.FromManifestText(stored.ReadSpecificationText()).GetValue("platform"));
			lab.BootOptions("vm", "network-mode=test");
			var stageReply = lab.Execute("stage device=vm platform=x86");
			Assert.Contains(stageReply, line => line.StartsWith("# warning ") && line.Contains("input package platform 'x64'", StringComparison.OrdinalIgnoreCase));
			var disk = File.ReadAllBytes(Path.Combine(deviceFolder, "image", "image.img"));
			Assert.Contains(Encoding.UTF8.GetBytes("lab-ip="), disk);
			Assert.Contains(Encoding.UTF8.GetBytes("lab-port="), disk);
			Assert.Contains(Encoding.UTF8.GetBytes("network-mode=test"), disk);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void UnknownKernelPlatformIsFiledAndOnlyFailsAtImageStageWithErrorRecords()
	{
		var root = NewRoot();
		var deviceFolder = Path.Combine(root, "device");
		var kernel = Path.Combine(root, "not-an-elf.bin");
		Directory.CreateDirectory(deviceFolder);
		File.WriteAllBytes(kernel, new byte[512]);

		try
		{
			var filed = ComposerIntegration.FileKernel(deviceFolder, kernel);
			Assert.True(filed.IsComposerPackage);
			Assert.Equal("unknown", filed.Manifest.Platform);
			var error = Assert.Throws<LabException>(() => ComposerIntegration.ComposeForStage(deviceFolder, "x64", "bios", false));
			Assert.Equal("bad-image", error.Code);
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package.zip")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "error.txt")));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "image.img")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}


	[Fact]
	public void FileKernelRunnerFailureFilesItsErrorRecordAndReturnsFailure()
	{
		var root = NewRoot();
		var deviceFolder = Path.Combine(root, "device");
		Directory.CreateDirectory(deviceFolder);
		var kernel = Path.Combine(root, "locked-kernel.bin");
		File.WriteAllBytes(kernel, ElfKernel(62));

		try
		{
			using (new FileStream(kernel, FileMode.Open, FileAccess.Read, FileShare.None))
			{
				var error = Assert.Throws<LabException>(() => ComposerIntegration.FileKernel(deviceFolder, kernel));
				Assert.Equal("bad-image", error.Code);
				Assert.Contains("being used", error.Message, StringComparison.OrdinalIgnoreCase);
			}

			using var stored = new ZipVirtualPackage(Path.Combine(deviceFolder, "image", "package.zip"));
			Assert.NotNull(stored.ResolveFile("error.txt"));
			Assert.Null(VirtualContainer.FromManifestText(stored.ReadSpecificationText()).GetValue("image"));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void FileKernelSurfacesComposerPackageWriteFailureDirectly()
	{
		var root = NewRoot();
		var deviceFolder = Path.Combine(root, "device");
		var workFolder = Path.Combine(deviceFolder, ".composer-work");
		Directory.CreateDirectory(Path.Combine(workFolder, "system-package.zip"));
		var kernel = Path.Combine(root, "kernel.bin");
		File.WriteAllBytes(kernel, ElfKernel(62));

		try
		{
			var error = Assert.Throws<LabException>(() => ComposerIntegration.FileKernel(deviceFolder, kernel));
			Assert.Equal("bad-image", error.Code);
			Assert.Contains("failed to write the kernel package", error.Message, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("could not be loaded", error.Message, StringComparison.OrdinalIgnoreCase);
			Assert.False(Directory.Exists(Path.Combine(deviceFolder, "image")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

}
