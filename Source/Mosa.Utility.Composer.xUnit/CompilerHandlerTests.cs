// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Composer.Compiler;
using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public class CompilerHandlerTests
{
	[Theory]
	[InlineData("kernel-x64.bin", 3, "x86")]
	[InlineData("kernel-no-platform.bin", 62, "x64")]
	[InlineData("MOSA-ARM32.BIN", 40, "arm32")]
	[InlineData("kernel-no-platform.bin", 183, "arm64")]
	[InlineData("kernel-no-platform.bin", 243, "riscv64")]
	public void PlatformComesFromTheElfMachine(string fileName, ushort machine, string expectedPlatform)
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile(fileName, Fixtures.ElfKernel(64, machine));

		var container = new VirtualContainer();
		var handler = new KernelFileHandler(path);
		handler.Apply(container);

		Assert.Equal(fileName, container.GetValue("kernel"));
		Assert.Equal(expectedPlatform, container.GetValue("platform"));
		Assert.Empty(handler.Warnings);

		var kernel = container.GetFile(fileName);
		Assert.NotNull(kernel);
		Assert.Equal(64, kernel.Length);
	}

	[Fact]
	public void BigEndianElfMachineIsRecognized()
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel.bin", Fixtures.ElfKernel(64, 243, bigEndian: true));

		var container = new VirtualContainer();
		new KernelFileHandler(path).Apply(container);

		Assert.Equal("riscv64", container.GetValue("platform"));
	}

	[Fact]
	public void ExplicitPlatformMismatchWarnsAndUsesTheElfPlatform()
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel.bin", Fixtures.ElfKernel(64, 3));
		var handler = new KernelFileHandler(path, "x64");
		var container = new VirtualContainer();

		handler.Apply(container);

		Assert.Equal("x86", container.GetValue("platform"));
		Assert.Contains("does not match", Assert.Single(handler.Warnings));
	}

	[Fact]
	public void ExplicitMatchingPlatformDoesNotWarn()
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel.bin", Fixtures.ElfKernel(64, 62));
		var handler = new KernelFileHandler(path, "X64");

		handler.Apply(new VirtualContainer());

		Assert.Empty(handler.Warnings);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(999)]
	public void UnknownElfMachineLeavesPlatformUnset(int machine)
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel-x86.bin", Fixtures.ElfKernel(64, (ushort)machine));
		var container = new VirtualContainer();

		new KernelFileHandler(path, "x64").Apply(container);

		Assert.Null(container.GetValue("platform"));
	}

	[Fact]
	public void NonElfKernelFilenameDoesNotProvidePlatform()
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel-x86.bin", Fixtures.SeededKernel(64));
		var container = new VirtualContainer();

		new KernelFileHandler(path).Apply(container);

		Assert.Null(container.GetValue("platform"));
	}

	[Fact]
	public void ManifestHandlerImportsPairsCommandsAndMetadataInOrder()
	{
		// The kernel manifest example of Composer specification §6.1.
		const string manifest =
			"kernel=mosa.bin\n" +
			"platform=x86\n" +
			"\n" +
			"file library-boot.obj # additional one time code for boot\n" +
			"\n" +
			"metadata map.txt # link map\n" +
			"metadata debug.txt # debug info\n" +
			"\n" +
			"setting optimization=o9\n" +
			"\n" +
			"cmdline={original command line}\n";

		var container = new VirtualContainer();
		new ManifestFileHandler(new StringReader(manifest)).Apply(container);

		Assert.Equal("mosa.bin", container.GetValue("kernel"));
		Assert.Equal("x86", container.GetValue("platform"));
		Assert.Equal("{original command line}", container.GetValue("cmdline"));
		Assert.Equal("o9", container.GetValue("setting optimization"));

		var commands = container.Commands.ToArray();
		Assert.Equal(3, commands.Length);
		Assert.Equal("library-boot.obj", Assert.IsType<FileCommand>(commands[0]).Source);
		Assert.Equal("map.txt", Assert.IsType<MetadataCommand>(commands[1]).FileName);
		Assert.Equal("debug.txt", Assert.IsType<MetadataCommand>(commands[2]).FileName);

		// The §6.1 descriptions are the lines' comments, and they survive
		// the import — and a re-serialization — on their commands.
		Assert.Equal("additional one time code for boot", commands[0].Comment);
		Assert.Equal("link map", commands[1].Comment);
		Assert.Equal("debug info", commands[2].Comment);
		Assert.Contains("file library-boot.obj # additional one time code for boot", container.ToManifestText());
		Assert.Contains("metadata map.txt # link map", container.ToManifestText());
	}
}
