// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ImageTests
{
	private static string MakeLooseSource(string arch)
	{
		var source = Path.Combine(Path.GetTempPath(), "MosaLabSrc-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(source, "files"));
		File.WriteAllText(Path.Combine(source, "kernel.bin"), "KERNELBYTES");
		File.WriteAllText(Path.Combine(source, "files", "TEST.TXT"), "This is a test file.");

		new ImageManifest("TestWorld", arch, "Debug", "b1", "loose", "kernel.bin",
			new[] { new ImageManifest.FileEntry("TEST.TXT", 20) }).Save(Path.Combine(source, "manifest.txt"));

		return source;
	}

	[Fact]
	public void FileAndStageLooseSet()
	{
		var source = MakeLooseSource("x64");
		var deviceFolder = Path.Combine(Path.GetTempPath(), "MosaLabDev-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(deviceFolder);

		try
		{
			var image = DeviceImage.FileInto(deviceFolder, source, null);
			Assert.Equal("TestWorld-x64-Debug", image.Identity);
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "kernel.bin")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "files", "TEST.TXT")));

			var limine = LimineConfig.Generate(image.Manifest, new LimineOptions("192.168.1.5", 4100, "K7Q-3XD-001", DeviceImage.LooseKernelName, null));
			var instance = image.Stage(deviceFolder, limine);

			Assert.True(instance.LimineEmbedded);
			Assert.True(File.Exists(Path.Combine(instance.Folder, "mosa.bin")));
			Assert.True(File.Exists(Path.Combine(instance.Folder, "TEST.TXT")));

			var config = File.ReadAllText(Path.Combine(instance.Folder, "limine.conf"));
			Assert.Contains("timeout: 0", config.Split('\n').Select(line => line.Trim()));
			Assert.Contains("cmdline: lab-ip=192.168.1.5 lab-port=4100 lab-token=K7Q-3XD-001", config);
			Assert.Contains("path: boot():/mosa.bin", config);
		}
		finally
		{
			Directory.Delete(source, true);
			Directory.Delete(deviceFolder, true);
		}
	}

	[Fact]
	public void Arm64UsesTheLimineV4Configuration()
	{
		var manifest = new ImageManifest("MOSA", "arm64", "Default", string.Empty, "image", "image.img", Array.Empty<ImageManifest.FileEntry>());
		var config = LimineConfig.Generate(manifest, new LimineOptions("192.168.1.5", 4100, "K7Q-3XD-001", "kernel.bin", null));
		var lines = config.Split('\n').Select(line => line.Trim()).ToArray();

		Assert.Equal("limine.cfg", LimineConfig.FileNameFor(config));
		Assert.Contains("TIMEOUT=0", lines);
		Assert.Contains("KERNEL_PATH=boot:///kernel.bin", lines);
		Assert.Contains("CMDLINE=lab-ip=192.168.1.5 lab-port=4100 lab-token=K7Q-3XD-001", lines);
	}

	[Fact]
	public void StageCanKeepLimineConfigInMemoryForPxe()
	{
		var source = MakeLooseSource("x64");
		var deviceFolder = Path.Combine(Path.GetTempPath(), "MosaLabDev-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(deviceFolder);

		try
		{
			var image = DeviceImage.FileInto(deviceFolder, source, null);
			var limine = LimineConfig.Generate(image.Manifest, new LimineOptions("192.168.1.5", 4100, "K7Q-3XD-001", DeviceImage.LooseKernelName, null));
			var instance = image.Stage(deviceFolder, limine, persistLimineConfig: false);

			Assert.False(instance.LimineEmbedded);
			Assert.False(File.Exists(Path.Combine(instance.Folder, "limine.conf")));
			Assert.Equal(limine, instance.TftpLimineConfig);
			Assert.True(File.Exists(Path.Combine(instance.Folder, "mosa.bin")));
			Assert.True(File.Exists(Path.Combine(instance.Folder, "TEST.TXT")));
		}
		finally
		{
			Directory.Delete(source, true);
			Directory.Delete(deviceFolder, true);
		}
	}

	[Fact]
	public void StageAppendsBootOptionsAfterTheLabValues()
	{
		var source = MakeLooseSource("x64");
		var home = Path.Combine(Path.GetTempPath(), "MosaLabHome-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-b", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			lab.FileImage("qemu-b", source);

			string StagedCommandLine()
			{
				lab.Stage("qemu-b");
				var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-b"));
				return File.ReadAllLines(Path.Combine(deviceFolder, "instance", "limine.conf"))
					.Single(line => line.Contains("cmdline:"));
			}

			Assert.Matches(@"cmdline: lab-ip=\S+ lab-port=\d+$", StagedCommandLine());

			lab.BootOptions("qemu-b", "virtio-dma=identity,windowsdisplay=virtio wallpaper=mosa");
			Assert.Matches(@"cmdline: lab-ip=\S+ lab-port=\d+ virtio-dma=identity,windowsdisplay=virtio wallpaper=mosa$", StagedCommandLine());
		}
		finally
		{
			Directory.Delete(source, true);
			Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData("x64", "x64", true)]
	[InlineData("x64", "x86", true)]
	[InlineData("x86", "x64", false)]
	[InlineData("arm64", "arm64", true)]
	[InlineData("arm64", "arm32", false)]
	[InlineData("riscv64", "riscv64", true)]
	[InlineData("riscv64", "x64", false)]
	[InlineData("x64", "riscv64", false)]
	public void PlatformCeiling(string devicePlatform, string imagePlatform, bool expected)
	{
		var source = MakeLooseSource(imagePlatform);
		var deviceFolder = Path.Combine(Path.GetTempPath(), "MosaLabDev-" + Guid.NewGuid().ToString("N"));

		try
		{
			var image = DeviceImage.FileInto(deviceFolder, source, null);
			Assert.Equal(expected, image.MatchesPlatform(devicePlatform));
		}
		finally
		{
			Directory.Delete(source, true);
			if (Directory.Exists(deviceFolder))
				Directory.Delete(deviceFolder, true);
		}
	}

	[Theory]
	[InlineData("arch=x86\n")]
	[InlineData("arch=x86\nplatform=\n")]
	public void ManifestRequiresPlatform(string values)
	{
		var folder = Path.Combine(Path.GetTempPath(), "MosaLabManifest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		var path = Path.Combine(folder, "manifest.txt");

		try
		{
			File.WriteAllText(path, "name=Test\n" + values);
			var error = Assert.Throws<LabException>(() => ImageManifest.Load(path));
			Assert.Equal("bad-image", error.Code);
			Assert.Contains("platform", error.Message);
		}
		finally
		{
			Directory.Delete(folder, true);
		}
	}

	[Fact]
	public void PlatformMismatchIsRejectedBeforeStaging()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabMismatch-" + Guid.NewGuid().ToString("N"));
		var source = Path.Combine(root, "source");
		var home = Path.Combine(root, "home");
		Directory.CreateDirectory(source);
		File.WriteAllText(Path.Combine(source, "kernel.bin"), "KERNEL");
		new ImageManifest("Test", "x64", "Debug", "b1", "loose", "kernel.bin", Array.Empty<ImageManifest.FileEntry>())
			.Save(Path.Combine(source, "manifest.txt"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x86" });
			lab.FileImage("vm", source);
			var error = Assert.Throws<LabException>(() => lab.Stage("vm"));
			Assert.Equal("platform-mismatch", error.Code);
			Assert.Empty(Directory.GetDirectories(home, "instance", SearchOption.AllDirectories));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Theory]
	[InlineData("riscv64", "riscv64", true)]
	[InlineData("x64", "riscv64", false)]
	[InlineData("riscv64", "x64", false)]
	public void RiscV64StagesOnlyOnRiscV64(string devicePlatform, string imagePlatform, bool accepted)
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabRiscV-" + Guid.NewGuid().ToString("N"));
		var source = Path.Combine(root, "source");
		var home = Path.Combine(root, "home");
		Directory.CreateDirectory(source);
		File.WriteAllText(Path.Combine(source, "kernel.bin"), "KERNEL");
		new ImageManifest("Test", imagePlatform, "Debug", "b1", "image", "kernel.bin", Array.Empty<ImageManifest.FileEntry>())
			.Save(Path.Combine(source, "manifest.txt"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = devicePlatform, ["qemu-boot"] = "kernel" });
			lab.FileImage("vm", source);

			if (accepted)
			{
				lab.Stage("vm");
				Assert.Single(Directory.GetDirectories(home, "instance", SearchOption.AllDirectories));
			}
			else
			{
				Assert.Equal("platform-mismatch", Assert.Throws<LabException>(() => lab.Stage("vm")).Code);
				Assert.Empty(Directory.GetDirectories(home, "instance", SearchOption.AllDirectories));
			}
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void BareKernelIsNotComposedForRiscV64()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabRiscVBare-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		var kernel = Path.Combine(root, "mosa.bin");
		File.WriteAllText(kernel, "KERNEL");

		try
		{
			var deviceFolder = Path.Combine(root, "device");
			var filed = ComposerIntegration.FileInto(deviceFolder, kernel, null, "riscv64", "bios");
			Assert.Equal("unknown", filed.Manifest.Platform);
			var error = Assert.Throws<LabException>(() => ComposerIntegration.ComposeForStage(deviceFolder, "riscv64", "bios", false));
			Assert.Equal("bad-image", error.Code);
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "error.txt")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void ChecksParseAndEvaluate()
	{
		var checks = SerialLogValidation.Parse("1,Boot,contains \"KERNEL\"\n2,Done,count \"OK\" >= 2\n");
		Assert.Empty(checks.Evaluate("KERNEL OK OK"));
		Assert.NotEmpty(checks.Evaluate("KERNEL OK"));
		Assert.Throws<FormatException>(() => SerialLogValidation.Parse("2,Late,contains \"X\"\n1,Early,contains \"Y\"\n"));
	}
}
