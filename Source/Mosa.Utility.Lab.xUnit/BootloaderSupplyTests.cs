// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Mosa.Utility.Composer;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public sealed class BootloaderSupplyTests : IDisposable
{
	private readonly string root = Path.Combine(Path.GetTempPath(), "MosaLabBootloaders-" + Guid.NewGuid().ToString("N"));

	public BootloaderSupplyTests() => Directory.CreateDirectory(root);

	[Theory]
	[InlineData("x86", 3, "bios")]
	[InlineData("x64", 62, "bios")]
	[InlineData("x64", 62, "uefi")]
	[InlineData("arm64", 183, "uefi")]
	public void LooseKernelUsesHomePackageSelectedBySpecification(string platform, int machine, string firmware)
	{
		var home = Path.Combine(root, "home");
		var kernel = WriteKernel(machine);
		var marker = "home bootloader " + platform;
		var bootloaderPackage = WriteBootloaderPackage(home, "unrelated-name.zip", platform, marker);

		using var lab = new Lab(new LabOptions(home, 0, null, null, true));
		lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = platform, ["qemu-firmware"] = firmware });
		lab.FileKernel("vm", kernel);
		lab.Stage("vm");

		var deviceFolder = Directory.GetDirectories(home).Single(path => File.Exists(Path.Combine(path, "device.txt")));
		Assert.Contains(Encoding.ASCII.GetBytes(marker), File.ReadAllBytes(Path.Combine(deviceFolder, "image", "image.img")));
		using var source = ZipFile.OpenRead(bootloaderPackage);
		using var specificationStream = source.GetEntry("package-specification.txt").Open();
		using var specificationBytes = new MemoryStream();
		specificationStream.CopyTo(specificationBytes);
		Assert.Contains(Directory.GetFiles(Path.Combine(deviceFolder, "image"), "package-specification-*.txt"),
			path => File.ReadAllBytes(path).SequenceEqual(specificationBytes.ToArray()));
		var specification = VirtualContainer.FromManifestText(File.ReadAllText(Path.Combine(deviceFolder, "image", "package-specification.txt")));
		Assert.Equal(platform, specification.GetValue("platform"));
		Assert.Contains(specification.Commands.OfType<Mosa.Utility.Composer.FileCommand>(), command =>
			firmware == "bios" ? command.Source == "limine-bios.sys" : command.Target == "EFI\\BOOT\\" + (platform == "arm64" ? "BOOTAA64.EFI" : "BOOTX64.EFI"));
	}

	[Fact]
	public void ReplacingHomePackageChangesTheNextComposeWithoutRestart()
	{
		var home = Path.Combine(root, "home");
		var kernel = WriteKernel(62);
		WriteBootloaderPackage(home, "material.zip", "x64", "first bootloader version");

		using var lab = new Lab(new LabOptions(home, 0, null, null, true));
		lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
		lab.FileKernel("vm", kernel);
		lab.Stage("vm");
		var deviceFolder = Directory.GetDirectories(home).Single(path => File.Exists(Path.Combine(path, "device.txt")));
		var imagePath = Path.Combine(deviceFolder, "image", "image.img");
		Assert.Contains(Encoding.ASCII.GetBytes("first bootloader version"), File.ReadAllBytes(imagePath));

		WriteBootloaderPackage(home, "material.zip", "x64", "second bootloader version");
		lab.Stage("vm");
		var image = File.ReadAllBytes(imagePath);
		Assert.Contains(Encoding.ASCII.GetBytes("second bootloader version"), image);
		Assert.DoesNotContain(Encoding.ASCII.GetBytes("first bootloader version"), image);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void InputBootloaderIsTheFallbackWhenHomeDoesNotCoverPlatform(bool differentHomePlatform)
	{
		var home = Path.Combine(root, "home");
		if (differentHomePlatform)
			WriteBootloaderPackage(home, "x64.zip", "arm64", "other platform bootloader");
		var input = WriteBootloaderPackage(root, "input.zip", "x64", "input carried bootloader", includeKernel: true);

		using var lab = new Lab(new LabOptions(home, 0, null, null, true));
		lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
		lab.Stage("vm", input);
		var deviceFolder = Directory.GetDirectories(home).Single(path => File.Exists(Path.Combine(path, "device.txt")));
		Assert.Contains(Encoding.ASCII.GetBytes("input carried bootloader"), File.ReadAllBytes(Path.Combine(deviceFolder, "image", "image.img")));
	}

	[Fact]
	public void HomeBootloaderOverridesInputMaterial()
	{
		var home = Path.Combine(root, "home");
		WriteBootloaderPackage(home, "material.zip", "x64", "home selected bootloader");
		var input = WriteBootloaderPackage(root, "input.zip", "x64", "input carried bootloader", includeKernel: true);

		using var lab = new Lab(new LabOptions(home, 0, null, null, true));
		lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
		lab.Stage("vm", input);
		var deviceFolder = Directory.GetDirectories(home).Single(path => File.Exists(Path.Combine(path, "device.txt")));
		var image = File.ReadAllBytes(Path.Combine(deviceFolder, "image", "image.img"));
		Assert.Contains(Encoding.ASCII.GetBytes("home selected bootloader"), image);
		Assert.DoesNotContain(Encoding.ASCII.GetBytes("input carried bootloader"), image);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UnsupportedBuiltInBootloaderFailsOnlyForImageBoot(bool imageBoot)
	{
		var home = Path.Combine(root, "home");
		var device = Path.Combine(root, "device");
		Directory.CreateDirectory(device);
		ComposerIntegration.FileKernel(device, WriteKernel(243));

		if (imageBoot)
		{
			var error = Assert.Throws<LabException>(() => ComposerIntegration.ComposeForStage(device, "riscv64", "bios", true, homeFolder: home));
			Assert.Contains("bootloader", error.Message);
			Assert.True(File.Exists(Path.Combine(device, "image", "error.txt")));
			Assert.False(File.Exists(Path.Combine(device, "image", "image.img")));
		}
		else
		{
			var image = ComposerIntegration.ComposeForStage(device, "riscv64", "bios", false, homeFolder: home);
			Assert.True(File.Exists(Path.Combine(device, "image", image.ArtifactName)));
		}
	}

	[Fact]
	public void BareX86KernelUsesBuiltInBiosBootloaderWhenHomePackageIsMissing()
	{
		var home = Path.Combine(root, "home");
		var device = Path.Combine(root, "device");
		Directory.CreateDirectory(device);
		ComposerIntegration.FileKernel(device, WriteKernel(3));

		var image = ComposerIntegration.ComposeForStage(device, "x86", "bios", true, homeFolder: home);
		var specification = VirtualContainer.FromManifestText(File.ReadAllText(Path.Combine(device, "image", VirtualPackage.PackageSpecificationName)));
		using var bootCode = BootloaderResources.Open("Limine.limine-bios-hdd.bin");
		var expectedBootCode = new byte[440];
		bootCode.ReadExactly(expectedBootCode);
		var imageBytes = File.ReadAllBytes(Path.Combine(device, "image", image.ArtifactName));

		Assert.True(File.Exists(Path.Combine(device, "image", image.ArtifactName)));
		Assert.Equal("limine-bios-hdd.bin", specification.GetValue("bootcode"));
		Assert.Contains(specification.Commands.OfType<Mosa.Utility.Composer.FileCommand>(), command => command.Source == "limine-bios.sys");
		Assert.Equal(expectedBootCode, imageBytes[..440]);
	}

	[Fact]
	public void BareX64KernelUsesBuiltInUefiBootloaderWhenHomePackageIsMissing()
	{
		var home = Path.Combine(root, "home");
		var device = Path.Combine(root, "device");
		Directory.CreateDirectory(device);
		ComposerIntegration.FileKernel(device, WriteKernel(62));

		var image = ComposerIntegration.ComposeForStage(device, "x64", "uefi", true, homeFolder: home);
		var specification = VirtualContainer.FromManifestText(File.ReadAllText(Path.Combine(device, "image", VirtualPackage.PackageSpecificationName)));

		Assert.True(File.Exists(Path.Combine(device, "image", image.ArtifactName)));
		Assert.Contains(specification.Commands.OfType<Mosa.Utility.Composer.FileCommand>(), command =>
			command.Source == "BOOTX64.EFI" && command.Target == "EFI\\BOOT\\BOOTX64.EFI");
	}

	[Fact]
	public void IncompleteCoveringPackageDoesNotFallBackToInputBootloader()
	{
		var home = Path.Combine(root, "home");
		var package = WriteBootloaderPackage(home, "material.zip", "x64", "home selected bootloader");
		var input = WriteBootloaderPackage(root, "input.zip", "x64", "input carried bootloader", includeKernel: true);

		using (var archive = ZipFile.Open(package, ZipArchiveMode.Update))
		{
			archive.GetEntry("package-specification.txt").Delete();
			WriteEntry(archive, "package-specification.txt", Encoding.UTF8.GetBytes("platform=x64\nbootcode=bootcode.bin\nfile bootcode.bin\n"));
		}

		var device = Path.Combine(root, "device");
		Directory.CreateDirectory(device);
		ComposerIntegration.FileInto(device, input, null, "x64", "bios");

		var error = Assert.Throws<LabException>(() => ComposerIntegration.ComposeForStage(device, "x64", "bios", true, homeFolder: home));
		Assert.Contains("limine-bios.sys", error.Message);
		Assert.True(File.Exists(Path.Combine(device, "image", "error.txt")));
		Assert.False(File.Exists(Path.Combine(device, "image", "image.img")));
	}

	[Fact]
	public void PxeDeviceAlsoComposesWithHomeBootloaderPackage()
	{
		var home = Path.Combine(root, "home");
		var device = Path.Combine(root, "device");
		Directory.CreateDirectory(device);
		WriteBootloaderPackage(home, "material.zip", "x64", "home bootloader");
		ComposerIntegration.FileKernel(device, WriteKernel(62));

		var image = ComposerIntegration.ComposeForStage(device, "x64", "bios", false, homeFolder: home);
		Assert.True(File.Exists(Path.Combine(device, "image", image.ArtifactName)));
	}

	[Fact]
	public void DuplicateCoveringPackagesFailExplicitlyAtInjection()
	{
		var home = Path.Combine(root, "home");
		var device = Path.Combine(root, "device");
		Directory.CreateDirectory(device);
		WriteBootloaderPackage(home, "one.zip", "x64", "one");
		WriteBootloaderPackage(home, "two.zip", "x64", "two");
		ComposerIntegration.FileKernel(device, WriteKernel(62));

		var error = Assert.Throws<LabException>(() => ComposerIntegration.ComposeForStage(device, "x64", "bios", true, homeFolder: home));
		Assert.Contains("More than one", error.Message);
		Assert.True(File.Exists(Path.Combine(device, "image", "error.txt")));
	}

	private string WriteKernel(int machine)
	{
		var path = Path.Combine(root, "kernel.bin");
		File.WriteAllBytes(path, KernelBytes(machine));
		return path;
	}

	private static byte[] KernelBytes(int machine)
	{
		var bytes = new byte[2048];
		bytes[0] = 0x7f;
		bytes[1] = (byte)'E';
		bytes[2] = (byte)'L';
		bytes[3] = (byte)'F';
		bytes[4] = 2;
		bytes[5] = 1;
		bytes[18] = (byte)machine;
		return bytes;
	}

	private static string WriteBootloaderPackage(string home, string name, string platform, string marker, bool includeKernel = false)
	{
		var folder = includeKernel ? home : Path.Combine(home, "bootloaders");
		Directory.CreateDirectory(folder);
		var path = Path.Combine(folder, name);
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
		var specification = $"platform={platform}\nbootcode=bootcode.bin\nfile bootcode.bin\nfile limine-bios.sys\nfile BOOTX64.EFI\nfile BOOTAA64.EFI\n";
		if (includeKernel)
			specification = "kernel=kernel.bin\n" + specification;

		WriteEntry(archive, "package-specification.txt", Encoding.UTF8.GetBytes(specification));
		WriteEntry(archive, "bootcode.bin", new byte[440]);
		foreach (var bootFile in new[] { "limine-bios.sys", "BOOTX64.EFI", "BOOTAA64.EFI" })
			WriteEntry(archive, bootFile, Encoding.ASCII.GetBytes(marker));
		if (includeKernel)
			WriteEntry(archive, "kernel.bin", KernelBytes(62));
		return path;
	}

	private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
	{
		using var stream = archive.CreateEntry(name).Open();
		stream.Write(bytes);
	}

	public void Dispose() => Directory.Delete(root, true);
}
