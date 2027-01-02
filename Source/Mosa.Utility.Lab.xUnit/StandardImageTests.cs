// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Mosa.Utility.Composer;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class StandardImageTests
{
	private static byte[] Kernel(ushort machine)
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

	[Fact]
	public void BareKernelFilesSystemPackageAndBuildsImageOnlyAtStage()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabKernel-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(root, "home");
		Directory.CreateDirectory(root);
		var kernel = Path.Combine(root, "nova test.bin");
		var kernelBytes = Kernel(62);
		File.WriteAllBytes(kernel, kernelBytes);

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64", ["qemu-boot"] = "kernel" });
			lab.FileKernel("qemu-s", kernel);

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-s"));
			var packagePath = Path.Combine(deviceFolder, "image", "package.zip");
			Assert.True(File.Exists(packagePath));
			using (var package = new ZipArchive(File.OpenRead(packagePath), ZipArchiveMode.Read))
			{
				Assert.NotNull(package.GetEntry("package-specification.txt"));
				Assert.NotNull(package.GetEntry("TEST.TXT"));
				Assert.Null(VirtualContainer.FromManifestText(ReadPackageSpecification(packagePath)).GetValue("image"));
			}
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "mosa.img")));

			lab.Stage("qemu-s");
			Assert.Equal(kernelBytes, File.ReadAllBytes(Path.Combine(deviceFolder, "instance", DeviceImage.LooseKernelName)));
			using var imagePackage = new ZipArchive(File.OpenRead(packagePath), ZipArchiveMode.Read);
			Assert.Null(VirtualContainer.FromManifestText(ReadPackageSpecification(packagePath)).GetValue("image"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "image.img")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification.txt")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	private static string ReadPackageSpecification(string packagePath)
	{
		using var package = new ZipArchive(File.OpenRead(packagePath), ZipArchiveMode.Read);
		using var reader = new StreamReader(package.GetEntry("package-specification.txt").Open());
		return reader.ReadToEnd();
	}

	[Fact]
	public void DiskBootUsesBuiltInUefiLoaderWhenKernelPackageHasNone()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabUefi-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(root, "home");
		Directory.CreateDirectory(root);
		var kernel = Path.Combine(root, "mosa.bin");
		File.WriteAllBytes(kernel, Kernel(62));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-u", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64", ["qemu-firmware"] = "uefi" });
			lab.FileKernel("qemu-u", kernel);
			lab.Stage("qemu-u");

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-u"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "image.img")));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "error.txt")));
			Assert.True(Directory.Exists(Path.Combine(deviceFolder, "instance")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void LegacyImageCommandAcceptsBareMosaBinAsKernel()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabMosaBin-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(root, "home");
		Directory.CreateDirectory(root);
		var kernel = Path.Combine(root, "mosa.bin");
		var kernelBytes = Kernel(3);
		File.WriteAllBytes(kernel, kernelBytes);

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x86", ["qemu-boot"] = "kernel" });
			lab.FileImage("qemu-s", kernel);
			lab.Stage("qemu-s");
			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-s"));
			Assert.Equal(kernelBytes, File.ReadAllBytes(Path.Combine(deviceFolder, "instance", DeviceImage.LooseKernelName)));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void AnyLooseKernelFilenameIsRecognizedByItsContents()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabArbitraryKernel-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(root, "home");
		Directory.CreateDirectory(root);
		var kernel = Path.Combine(root, "arbitrary-name.bin");
		File.WriteAllBytes(kernel, Kernel(62));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64", ["qemu-boot"] = "kernel" });
			lab.FileImage("qemu-s", kernel);
			lab.Stage("qemu-s");
			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-s"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package.zip")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "instance", DeviceImage.LooseKernelName)));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
