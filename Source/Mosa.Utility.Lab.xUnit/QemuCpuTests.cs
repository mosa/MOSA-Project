// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class QemuCpuTests
{
	[Theory]
	[InlineData("x64", null, null, "Haswell")]
	[InlineData("x86", null, "base", "core2duo")]
	[InlineData("x64", null, "sandybridge", "SandyBridge")]
	[InlineData("x64", null, "modern", "Haswell")]
	[InlineData("x64", "custom", "base", "custom")]
	[InlineData("arm64", "cortex-a57", null, "cortex-a57")]
	public void CpuArgumentRespectsExplicitModelAndRunGeneration(string platform, string explicitCpu, string generation, string expected)
	{
		var args = new List<string>();
		var config = new DeviceConfig { Platform = platform, QemuCpu = explicitCpu };

		QemuDevice.AddCpuArgument(args, config, generation);

		Assert.Equal(new[] { "-cpu", expected }, args);
	}

	[Theory]
	[InlineData("arm32")]
	[InlineData("arm64")]
	[InlineData("riscv64")]
	public void OtherPlatformsKeepTheirDefaultCpu(string platform)
	{
		var args = new List<string>();

		QemuDevice.AddCpuArgument(args, new DeviceConfig { Platform = platform }, null);

		Assert.Empty(args);
	}

	[Theory]
	[InlineData("arm64", "virt", "virt,gic-version=3")]
	[InlineData("arm64", "virt,gic-version=2", "virt,gic-version=2")]
	[InlineData("arm64", "raspi3b", "raspi3b")]
	[InlineData("riscv64", "virt", "virt")]
	public void Arm64VirtMachineDefaultsToGicVersion3(string platform, string machine, string expected)
		=> Assert.Equal(expected, QemuDevice.MachineFor(platform, machine));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void FiledComposerImagePreservesGeneration(bool zipped)
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabCpu-" + Guid.NewGuid().ToString("N"));
		var imageFolder = Path.Combine(root, "image");
		Directory.CreateDirectory(imageFolder);

		try
		{
			const string specification = "image=boot.img\nplatform=x64\ngeneration=sandybridge\n";

			if (zipped)
			{
				using var archive = ZipFile.Open(Path.Combine(imageFolder, "package.zip"), ZipArchiveMode.Create);
				using (var writer = new StreamWriter(archive.CreateEntry("package-specification.txt").Open()))
					writer.Write(specification);
				using var payload = archive.CreateEntry("boot.img").Open();
				payload.WriteByte(0);
			}
			else
			{
				File.WriteAllText(Path.Combine(imageFolder, "package-specification.txt"), specification);
				File.WriteAllBytes(Path.Combine(imageFolder, "boot.img"), [0]);
			}

			var image = DeviceImage.Load(root);

			Assert.Equal("sandybridge", image.Generation);
			Assert.Equal("sandybridge", image.WithWarnings(["warning"]).Generation);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
