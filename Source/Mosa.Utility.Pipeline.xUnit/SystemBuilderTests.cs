// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Mosa.Utility.Pipeline.Compiler;
using Mosa.Utility.Pipeline.System;
using Xunit;

namespace Mosa.Utility.Pipeline.xUnit;

public class SystemBuilderTests
{
	private static VirtualContainer KernelContainer(TempFolder folder, string fileName = "kernel-x64.bin", int length = 256)
	{
		var path = folder.WriteFile(fileName, Fixtures.SeededKernel(length));
		var container = new VirtualContainer();
		new KernelFileHandler(path).Apply(container);
		return container;
	}

	[Fact]
	public void KernelOnlyBuildAddsTheTestFileWithItsExactContent()
	{
		using var folder = new TempFolder();

		var system = new SystemBuilder().Build(KernelContainer(folder));

		Assert.Equal("kernel-x64.bin", system.GetValue("kernel"));
		Assert.Equal("x64", system.GetValue("platform"));

		var testFile = system.GetFile("TEST.TXT");
		Assert.NotNull(testFile);
		Assert.Equal("This is a test file.", Fixtures.ReadAllText(testFile));
		Assert.Contains(system.Commands, command => command is FileCommand file && file.Source == "TEST.TXT");
	}

	[Fact]
	public void LooseKernelManifestCarriesOnlyTheKernelAndPlatform()
	{
		using var folder = new TempFolder();

		var system = new SystemBuilder().Build(KernelContainer(folder));
		var manifest = system.ToManifestText();

		Assert.StartsWith("kernel=kernel-x64.bin\nplatform=x64\n", manifest);
	}

	[Fact]
	public void ComponentContentIsCopiedInAfterTheKernelAndItsSpecificationRenamed()
	{
		using var folder = new TempFolder();

		var componentZip = Path.Combine(folder.Path, "component.zip");
		using (var stream = File.Create(componentZip))
		using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
		{
			void AddEntry(string name, string content)
			{
				var entry = archive.CreateEntry(name);
				using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
				writer.Write(content);
			}

			AddEntry("component-specification.txt", "disktype=gpt\n\nfile payload.bin\nfile extras\\resource.bin\n");
			AddEntry("payload.bin", "PAYLOAD");
			AddEntry("extras/resource.bin", "RESOURCE");
		}

		using var component = new ZipVirtualPackage(componentZip);
		var system = new SystemBuilder().Build(KernelContainer(folder), [component]);

		// The component's pairs override, its commands come after the kernel's content.
		Assert.Equal("gpt", system.GetValue("disktype"));
		Assert.NotNull(system.GetFile("payload.bin"));
		Assert.NotNull(system.GetFile("extras\\resource.bin"));

		var renamed = system.GetFile("component-specification-1.txt");
		Assert.NotNull(renamed);
		Assert.Contains("payload.bin", Fixtures.ReadAllText(renamed));
		Assert.Null(system.GetFile("component-specification.txt"));

		var sources = system.Commands.OfType<FileCommand>().Select(command => command.Source).ToArray();
		Assert.Equal(["TEST.TXT", "payload.bin", "extras\\resource.bin"], sources);
	}

	[Fact]
	public void PlatformOptionIsRecordedOnlyWhenTheInputCarriesNone()
	{
		var withPlatform = new SystemBuilder().Build(new VirtualContainer(), null, new SystemBuilderOptions { Platform = "arm64" });
		Assert.Equal("arm64", withPlatform.GetValue("platform"));

		using var folder = new TempFolder();
		var ignored = new SystemBuilder().Build(KernelContainer(folder), null, new SystemBuilderOptions { Platform = "arm64" });
		Assert.Equal("x64", ignored.GetValue("platform"));
	}
}
