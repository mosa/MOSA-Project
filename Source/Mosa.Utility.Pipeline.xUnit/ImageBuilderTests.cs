// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.FileSystem.FAT;
using Mosa.Utility.Pipeline.Compiler;
using Mosa.Utility.Pipeline.Image;
using Mosa.Utility.Pipeline.System;
using Xunit;

namespace Mosa.Utility.Pipeline.xUnit;

public class ImageBuilderTests
{
	private static VirtualContainer KernelContainer(string kernelName, string platform, byte[] kernelBytes)
	{
		var container = new VirtualContainer();
		container.Add("kernel", kernelName);
		container.Add("platform", platform);
		container.Add(VirtualFile.FromBytes(kernelName, kernelBytes));
		return container;
	}

	private static SpecificationHandler SpecificationHandlerFor(TempFolder folder, string specificationText)
	{
		var path = folder.WriteText("image-specification.txt", specificationText);
		return new SpecificationHandler(new SpecificationVirtualPackage(path));
	}

	private sealed class TestInjectionHandler : ContainerHandler
	{
		private readonly Action<VirtualContainer> apply;

		public TestInjectionHandler(Action<VirtualContainer> apply)
		{
			this.apply = apply;
		}

		public override void Apply(VirtualContainer container) => apply(container);
	}

	[Fact]
	public void SpecificationResolvesPlusSizeAgainstTheContent()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1 << 20));
		var handler = SpecificationHandlerFor(folder,
			"disktype=gpt\n\npartition=boot\nsize=+5M\nfilesystem=fat32\nlabel=mosa\nbootable=true\n");

		handler.Apply(container);

		var layout = handler.Layout;
		Assert.Equal("gpt", layout.DiskType);
		Assert.Equal("x64", layout.Platform);

		// Content (1 MiB) plus 5 MiB of headroom — here the silent FAT32
		// minimum (65,525 clusters) is larger than both, and wins.
		Assert.True(layout.Partitions[0].Size >= (1 << 20) + (5 << 20), $"Partition size was {layout.Partitions[0].Size}.");
		Assert.True(layout.Partitions[0].Size >= 33L << 20, $"Partition size was {layout.Partitions[0].Size}.");
		Assert.True(layout.DiskSize >= layout.Partitions[0].Offset + layout.Partitions[0].Size);
		Assert.Equal(SizeValueFormat(layout), container.GetValue("disksize"));
	}

	[Fact]
	public void PlusSizeAddsHeadroomBeyondTheFat32Minimum()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(40 << 20));
		var handler = SpecificationHandlerFor(folder,
			"partition=boot\nsize=+5M\nfilesystem=fat32\n");

		handler.Apply(container);

		// Well past the FAT32 minimum, +5M is content plus 5 MiB, plus
		// at most the FAT area's growth (a few hundred KiB).
		Assert.True(handler.Layout.Partitions[0].Size >= (45L << 20), $"Partition size was {handler.Layout.Partitions[0].Size}.");
		Assert.True(handler.Layout.Partitions[0].Size < (47L << 20), $"Partition size was {handler.Layout.Partitions[0].Size}.");
	}

	[Fact]
	public void Fat32MinimumIsAppliedSilently()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		var handler = SpecificationHandlerFor(folder,
			"partition=boot\nsize=1M\nfilesystem=fat32\n");

		handler.Apply(container);

		var sectors = (uint)(handler.Layout.Partitions[0].Size / 512);
		Assert.True(FatFileSystem.TryGetFormatGeometry(FatType.FAT32, sectors, out _, out _, out var clusters));
		Assert.True(clusters >= 65525, $"Cluster count was {clusters}.");
	}

	[Fact]
	public void LabelLongerThanElevenCharactersIsTruncated()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		var handler = SpecificationHandlerFor(folder,
			"partition=boot\nfilesystem=fat32\nlabel=ABCDEFGHIJKLMN\n");

		handler.Apply(container);

		Assert.Equal("ABCDEFGHIJK", handler.Layout.Partitions[0].Label);
		Assert.Equal("ABCDEFGHIJK", container.GetValue("label"));
	}

	[Fact]
	public void SpecificationPlatformDisagreementFails()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		var handler = SpecificationHandlerFor(folder,
			"platform=x86\n\npartition=boot\nfilesystem=fat32\n");

		var exception = Assert.Throws<InvalidOperationException>(() => handler.Apply(container));
		Assert.Contains("disagrees", exception.Message);
	}

	[Fact]
	public void ASecondPartitionIsRejectedInV1()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		var handler = SpecificationHandlerFor(folder,
			"partition=boot\nfilesystem=fat32\n\npartition=data\nfilesystem=fat32\n");

		Assert.Throws<NotSupportedException>(() => handler.Apply(container));
	}

	[Fact]
	public void ComponentPairsOverrideTheSpecification()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		container.Add("disktype", "mbr"); // a component pair, carried in the system package
		var handler = SpecificationHandlerFor(folder,
			"disktype=gpt\n\npartition=boot\nfilesystem=fat32\n");

		handler.Apply(container);

		Assert.Equal("mbr", handler.Layout.DiskType);
	}

	[Theory]
	[InlineData("x86", "mbr")]
	[InlineData("x64", "gpt")]
	[InlineData("arm64", "gpt")]
	public void DefaultLayoutFollowsThePlatform(string platform, string expectedDiskType)
	{
		var container = KernelContainer("kernel.bin", platform, Fixtures.SeededKernel(1 << 20));
		var handler = new DefaultImageHandler();

		handler.Apply(container);

		Assert.Equal(expectedDiskType, handler.Layout.DiskType);
		Assert.Equal("mosa", handler.Layout.Partitions[0].Label);
		Assert.True(handler.Layout.Partitions[0].Bootable);
		Assert.True(handler.Layout.Partitions[0].Size >= (1 << 20) + (5 << 20));
	}

	[Fact]
	public void InjectionOverridesDiskSettingsBeforeImageGenerationAndManifestRecording()
	{
		using var folder = new TempFolder();
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		var specBootCode = new byte[] { 1, 2, 3, 4 };
		var injectedBootCode = new byte[] { 9, 8, 7, 6, 5 };

		container.Add(VirtualFile.FromBytes("SPEC.BIN", specBootCode));
		container.Add(VirtualFile.FromBytes("INJECT.BIN", injectedBootCode));

		var specificationPath = folder.WriteText("image-specification.txt",
			"disktype=gpt\ndisksize=64M\nbootcode=SPEC.BIN\n\npartition=boot\nsize=auto\nfilesystem=fat32\n");
		var injection = new TestInjectionHandler(working =>
		{
			working.Add("disktype", "mbr");
			working.Add("disksize", "40M");
			working.Add("bootcode", "INJECT.BIN");
		});

		using var image = new MemoryStream();
		var result = new ImageBuilder().Build(container,
			new ImageBuilderOptions { SpecificationFile = specificationPath }, image, injection);

		Assert.Equal("mbr", result.GetValue("disktype"));
		Assert.Equal("40M", result.GetValue("disksize"));
		Assert.Equal("INJECT.BIN", result.GetValue("bootcode"));
		Assert.Equal(40L << 20, image.Length);

		var bytes = image.ToArray();
		Assert.Equal(0x0B, bytes[446 + 4]);
		Assert.Equal(injectedBootCode, bytes[..injectedBootCode.Length]);
	}

	[Fact]
	public void InjectionCanSupplyBootcodeThatWasNotConfiguredBeforeResolution()
	{
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		var bootCode = new byte[] { 9, 8, 7, 6, 5 };

		container.Add(VirtualFile.FromBytes("INJECT.BIN", bootCode));

		var injection = new TestInjectionHandler(working =>
		{
			working.Add("disktype", "mbr");
			working.Add("bootcode", "INJECT.BIN");
		});

		using var image = new MemoryStream();
		var result = new ImageBuilder().Build(container, new ImageBuilderOptions(), image, injection);

		Assert.Equal("INJECT.BIN", result.GetValue("bootcode"));
		Assert.Equal(bootCode, image.ToArray()[..bootCode.Length]);
	}

	[Fact]
	public void InjectionCanRepairAnInvalidPreInjectionDiskSize()
	{
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));

		container.Add("disksize", "1M");

		var injection = new TestInjectionHandler(working => working.Add("disksize", "40M"));

		using var image = new MemoryStream();
		var result = new ImageBuilder().Build(container, new ImageBuilderOptions(), image, injection);

		Assert.Equal("40M", result.GetValue("disksize"));
		Assert.Equal(40L << 20, image.Length);
	}

	[Fact]
	public void EndToEndGptImageContainsTheKernelAndTheTestFile()
	{
		using var folder = new TempFolder();
		var kernelBytes = Fixtures.SeededKernel(2 << 20);
		var kernelPath = folder.WriteFile("kernel-x64.bin", kernelBytes);

		var kernelContainer = new VirtualContainer();
		new KernelFileHandler(kernelPath).Apply(kernelContainer);
		var system = new SystemBuilder().Build(kernelContainer);

		using var image = new MemoryStream();
		var result = new ImageBuilder().Build(system, new ImageBuilderOptions(), image);

		Assert.Equal("gpt", result.GetValue("disktype"));
		Assert.Equal("mosa", result.GetValue("label"));

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile("kernel-x64.bin"));
		Assert.Equal("This is a test file.", global::System.Text.Encoding.UTF8.GetString(readBack.ReadFile("TEST.TXT")));
		Assert.Equal("mosa", readBack.VolumeLabel);
	}

	[Fact]
	public void EndToEndMbrImageIsBootableWithAFat32Partition()
	{
		using var folder = new TempFolder();
		var kernelBytes = Fixtures.SeededKernel(1 << 20);
		var kernelPath = folder.WriteFile("kernel-x86.bin", kernelBytes);

		using var image = new MemoryStream();
		new ImageBuilder().Build(kernelPath, new ImageBuilderOptions(), image);

		var bytes = image.ToArray();
		Assert.Equal(0x55, bytes[510]);
		Assert.Equal(0xAA, bytes[511]);
		Assert.Equal(0x80, bytes[446]);       // bootable flag
		Assert.Equal(0x0B, bytes[446 + 4]);   // FAT32 partition type

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile("kernel-x86.bin"));
	}

	[Fact]
	public void LastTargetWinsInTheFinalLayout()
	{
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		container.Add(VirtualFile.FromBytes("first.bin", [1, 1, 1]));
		container.Add(VirtualFile.FromBytes("second.bin", [2, 2, 2, 2]));
		container.Add(new FileCommand("first.bin", "DATA.BIN"));
		container.Add(new FileCommand("second.bin", "DATA.BIN"));

		using var image = new MemoryStream();
		new ImageBuilder().Build(container, new ImageBuilderOptions(), image);

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(new byte[] { 2, 2, 2, 2 }, readBack.ReadFile("DATA.BIN"));
	}

	[Fact]
	public void SpecificationPlacesANestedFile()
	{
		using var folder = new TempFolder();
		var bootBytes = Fixtures.SeededKernel(4096, seed: 7);
		var container = KernelContainer("kernel-x64.bin", "x64", Fixtures.SeededKernel(1024));
		container.Add(VirtualFile.FromBytes("BOOTX64.EFI", bootBytes));

		var specificationPath = folder.WriteText("image-specification.txt",
			"disktype=gpt\nplatform=x64\n\npartition=boot\nsize=+10M\nfilesystem=fat32\nlabel=mosa\nbootable=true\n\nselect boot\nfile BOOTX64.EFI EFI\\BOOT\\BOOTX64.EFI\n");

		using var image = new MemoryStream();
		new ImageBuilder().Build(container, new ImageBuilderOptions { SpecificationFile = specificationPath }, image);

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(bootBytes, readBack.ReadFile("EFI\\BOOT\\BOOTX64.EFI"));
	}

	[Fact]
	public void RealisticSizeKernelRoundTrips()
	{
		using var folder = new TempFolder();
		var kernelBytes = Fixtures.SeededKernel(12 << 20);
		var kernelPath = folder.WriteFile("kernel-x64.bin", kernelBytes);

		using var image = new MemoryStream();
		new ImageBuilder().Build(kernelPath, new ImageBuilderOptions(), image);

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile("kernel-x64.bin"));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	public void PackagePlatformMustResolveFromThePackageEvenWhenCommandLinePlatformIsGiven(string platform)
	{
		var container = new VirtualContainer();
		container.Add("kernel", "kernel.bin");
		container.Add(VirtualFile.FromBytes("kernel.bin", Fixtures.SeededKernel(1024)));

		if (platform != null)
			container.Add("platform", platform);

		using var image = new MemoryStream();
		var exception = Assert.Throws<InvalidOperationException>(() =>
			new ImageBuilder().Build(container, new ImageBuilderOptions { Platform = "x64" }, image));

		Assert.Contains("no platform= value", exception.Message);
	}

	[Fact]
	public void LooseKernelPlatformIsInferredFromItsFilename()
	{
		using var folder = new TempFolder();
		var kernelPath = folder.WriteFile("kernel-arm64.bin", Fixtures.SeededKernel(1024));

		using var image = new MemoryStream();
		var result = new ImageBuilder().Build(kernelPath, new ImageBuilderOptions(), image);

		Assert.Equal("arm64", result.GetValue("platform"));
		Assert.Equal("gpt", result.GetValue("disktype"));
	}

	[Fact]
	public void CommandLinePlatformIsIgnoredWhenTheInputCarriesOne()
	{
		var container = KernelContainer("kernel-x86.bin", "x86", Fixtures.SeededKernel(1024));

		using var image = new MemoryStream();
		var result = new ImageBuilder().Build(container, new ImageBuilderOptions { Platform = "x64" }, image);

		Assert.Equal("x86", result.GetValue("platform"));
		Assert.Equal("mbr", result.GetValue("disktype"));
	}

	private static string SizeValueFormat(ImageLayout layout)
	{
		var bytes = layout.DiskSize;
		return bytes % (1L << 20) == 0 ? $"{bytes / (1L << 20)}M" : bytes.ToString();
	}
}
