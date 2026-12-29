// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ImageTests
{
	static string MakeLooseSource(string arch)
	{
		var source = Path.Combine(Path.GetTempPath(), "MosaLabSrc-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(source, "files"));
		File.WriteAllText(Path.Combine(source, "kernel.bin"), "KERNELBYTES");
		File.WriteAllText(Path.Combine(source, "files", "TEST.TXT"), "This is a test file.");

		new ImageManifest("TestWorld", arch, "Debug", "b1", "loose", "kernel.bin",
			new[] { new ImageManifest.FileEntry("TEST.TXT", 20) }).Save(Path.Combine(source, "manifest.json"));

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
			Assert.Contains("cmdline: lab-ip=192.168.1.5 lab-port=4100 lab-token=K7Q-3XD-001", config);
			Assert.Contains("path: boot():/mosa.bin", config);
		}
		finally
		{
			Directory.Delete(source, true);
			Directory.Delete(deviceFolder, true);
		}
	}

	[Theory]
	[InlineData("x64", "x64", true)]
	[InlineData("x64", "x86", true)]
	[InlineData("x86", "x64", false)]
	[InlineData("arm64", "arm64", true)]
	[InlineData("arm64", "arm32", false)]
	public void ArchCeiling(string deviceArch, string imageArch, bool expected)
	{
		var image = DeviceImage.FileInto(Path.Combine(Path.GetTempPath(), "MosaLabDev-" + Guid.NewGuid().ToString("N")), MakeLooseSource(imageArch), null);
		Assert.Equal(expected, image.MatchesArch(deviceArch));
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
