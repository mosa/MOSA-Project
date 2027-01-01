// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.HardwareDebugger;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class RaspberryPiBootBundleTests
{
	private static readonly string[] RequiredFiles =
	[
		"bootcode.bin",
		"start.elf",
		"fixup.dat",
		"config.txt",
		"bcm2710-rpi-3-b-plus.dtb",
		"bcm2710-rpi-3-b.dtb"
	];

	[Fact]
	public void CompleteBundlePasses()
	{
		using var root = new TestRoot();
		CreateBundle(root.Path);

		Assert.Empty(RaspberryPiBootBundle.Check(root.Path));
	}

	[Theory]
	[InlineData("bootcode.bin")]
	[InlineData("start.elf")]
	[InlineData("fixup.dat")]
	[InlineData("config.txt")]
	[InlineData("bcm2710-rpi-3-b-plus.dtb")]
	[InlineData("bcm2710-rpi-3-b.dtb")]
	public void ReportsEachMissingRequiredFile(string fileName)
	{
		using var root = new TestRoot();
		CreateBundle(root.Path);
		File.Delete(System.IO.Path.Combine(root.Path, fileName));

		Assert.Contains(fileName, RaspberryPiBootBundle.Check(root.Path));
	}

	[Fact]
	public void ReportsMissingUartSettingByName()
	{
		using var root = new TestRoot();
		CreateBundle(root.Path, "kernel=kernel7.img\n");

		Assert.Contains("enable_uart=1", RaspberryPiBootBundle.Check(root.Path));
	}

	[Fact]
	public void ReportsMissingDefaultKernelByName()
	{
		using var root = new TestRoot();
		CreateBundle(root.Path, "enable_uart=1\n");
		File.Delete(System.IO.Path.Combine(root.Path, "kernel7.img"));

		Assert.Contains("kernel7.img", RaspberryPiBootBundle.Check(root.Path));
	}

	[Fact]
	public void ConfiguredKernelCanReplaceDefaultKernelName()
	{
		using var root = new TestRoot();
		CreateBundle(root.Path, "enable_uart=1\nkernel=custom.img\n");
		File.Delete(System.IO.Path.Combine(root.Path, "kernel7.img"));
		File.WriteAllText(System.IO.Path.Combine(root.Path, "custom.img"), "kernel");

		Assert.Empty(RaspberryPiBootBundle.Check(root.Path));
	}

	[Fact]
	public void ReportsMissingConfiguredKernelByName()
	{
		using var root = new TestRoot();
		CreateBundle(root.Path, "enable_uart=1\nkernel=custom.img\n");
		File.Delete(System.IO.Path.Combine(root.Path, "kernel7.img"));

		Assert.Contains("custom.img", RaspberryPiBootBundle.Check(root.Path));
	}

	[Fact]
	public void CopyKernelImageWritesKernel7ImageInTftpRoot()
	{
		using var root = new TestRoot();
		var source = System.IO.Path.Combine(root.Path, "built-arm32.img");
		var image = new byte[] { 1, 2, 3, 4 };
		File.WriteAllBytes(source, image);

		RaspberryPiBootBundle.CopyKernelImage(source, root.Path);

		Assert.Equal(image, File.ReadAllBytes(System.IO.Path.Combine(root.Path, "kernel7.img")));
	}

	private static void CreateBundle(string root, string config = "enable_uart=1\nkernel=kernel7.img\n")
	{
		foreach (var file in RequiredFiles)
			if (file != "config.txt")
				File.WriteAllText(System.IO.Path.Combine(root, file), file);

		File.WriteAllText(System.IO.Path.Combine(root, "config.txt"), config);
		File.WriteAllText(System.IO.Path.Combine(root, "kernel7.img"), "kernel");
	}

	private sealed class TestRoot : IDisposable
	{
		public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"mosa-pi-bundle-{Guid.NewGuid():N}");

		public TestRoot()
		{
			Directory.CreateDirectory(Path);
		}

		public void Dispose()
		{
			Directory.Delete(Path, true);
		}
	}
}
