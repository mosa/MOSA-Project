// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// The standard composition (spec 13.3, initial integration): a
// bare mosa.bin with no manifest composes the standard image -
// the kernel under its boot name, the lab's boot files and
// limine.conf injected, the static TEST.TXT alongside.
public class StandardImageTests
{
	[Fact]
	public void BareKernelComposesTheStandardImage()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLabHome-" + Guid.NewGuid().ToString("N"));
		var kernelFolder = Path.Combine(Path.GetTempPath(), "MosaLabKernel-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(kernelFolder);
		var kernel = Path.Combine(kernelFolder, "nova test.bin");
		File.WriteAllBytes(kernel, Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			lab.FileKernel("qemu-s", kernel);

			var show = lab.Show("qemu-s");
			Assert.Equal("mosa-x64-Default", show["image"]);

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-s"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "mosa.img")));

			lab.BootOptions("qemu-s", "ui=gui windowsdisplay=virtio");
			lab.Stage("qemu-s");

			var imagePath = Path.Combine(deviceFolder, "instance", "mosa.img");
			Assert.True(File.Exists(imagePath));
			Assert.Equal("kernel.bin", ImageManifest.Load(Path.Combine(deviceFolder, "image", "manifest.txt")).KernelFile);

			var config = EmbedTests.ReadConfig(imagePath);
			Assert.Contains("timeout: 0", config.Split('\n').Select(line => line.Trim()));
			Assert.Contains("path: boot():/kernel.bin", config);
			Assert.Contains("ui=gui windowsdisplay=virtio", config);

			lab.BootOptions("qemu-s", "ui=console");
			lab.Stage("qemu-s");
			config = EmbedTests.ReadConfig(imagePath);
			Assert.Contains("path: boot():/kernel.bin", config);
			Assert.Contains("ui=console", config);
			Assert.DoesNotContain("windowsdisplay=virtio", config);
		}
		finally
		{
			Directory.Delete(home, true);
			Directory.Delete(kernelFolder, true);
		}
	}

	[Fact]
	public void X64UefiDeviceComposesAUefiDisk()
	{
		var folder = Path.Combine(Path.GetTempPath(), "MosaLabKernel-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(folder, "home");
		Directory.CreateDirectory(folder);
		var kernel = Path.Combine(folder, "mosa.bin");
		File.WriteAllBytes(kernel, Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-u", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64", ["qemu-firmware"] = "uefi" });
			lab.FileKernel("qemu-u", kernel);
			lab.Stage("qemu-u");

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-u"));
			var imagePath = Path.Combine(deviceFolder, "instance", "mosa.img");
			var image = File.ReadAllBytes(imagePath);

			// A GPT disk carrying the UEFI loader, with the boot configuration in place
			Assert.Equal("EFI PART", Encoding.ASCII.GetString(image, 512, 8));
			Assert.True(image.AsSpan().IndexOf(StandardImage.Resource("Limine.BOOTX64.EFI")) >= 0);
			Assert.True(image.AsSpan().IndexOf("path: boot():/kernel.bin"u8) >= 0);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[Fact]
	public void LegacyImageCommandStillAcceptsBareMosaBin()
	{
		var folder = Path.Combine(Path.GetTempPath(), "MosaLabKernel-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(folder, "home");
		Directory.CreateDirectory(folder);
		var kernel = Path.Combine(folder, "mosa.bin");
		File.WriteAllBytes(kernel, Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x86" });
			lab.FileImage("qemu-s", kernel);
			lab.Stage("qemu-s");

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-s"));
			var config = EmbedTests.ReadConfig(Path.Combine(deviceFolder, "instance", "mosa.img"));
			Assert.Contains("path: boot():/kernel.bin", config);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[Fact]
	public void OtherBareFilesStillRefuse()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLabHome-" + Guid.NewGuid().ToString("N"));
		var folder = Path.Combine(Path.GetTempPath(), "MosaLabKernel-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		var other = Path.Combine(folder, "other.bin");
		File.WriteAllBytes(other, new byte[16]);

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			var exception = Assert.Throws<LabException>(() => lab.FileImage("qemu-s", other));
			Assert.Equal("bad-image", exception.Code);
		}
		finally
		{
			Directory.Delete(home, true);
			Directory.Delete(folder, true);
		}
	}
}
