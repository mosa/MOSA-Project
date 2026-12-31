// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Mosa.Utility.Pipeline.Compiler;
using Mosa.Utility.Pipeline.Image;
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

	private static MemoryStream ComponentZip(string specification, params (string Name, string Content)[] files)
	{
		var stream = new MemoryStream();

		using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
		{
			foreach (var (name, content) in files.Prepend(("component-specification.txt", specification)))
			{
				var entry = archive.CreateEntry(name);
				using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
				writer.Write(content);
			}
		}

		stream.Position = 0;
		return stream;
	}

	[Fact]
	public void DuplicateSourcesRetainTheirContentsAndTargetsAfterPackageRoundtrip()
	{
		using var firstStream = ComponentZip("bootcode=payload.bin\nfile payload.bin shared.txt\nfile payload.bin first.txt\n", ("payload.bin", "FIRST"));
		using var secondStream = ComponentZip("bootcode=PAYLOAD.BIN\nfile PAYLOAD.BIN SHARED.TXT\nfile PAYLOAD.BIN second.txt\nfile PAYLOAD.BIN\n", ("PAYLOAD.BIN", "SECOND"));
		using var first = new ZipVirtualPackage(firstStream);
		using var second = new ZipVirtualPackage(secondStream);
		var input = new VirtualContainer();

		input.Add("kernel", "payload.bin");
		input.Add("platform", "x64");
		input.Add(VirtualFile.FromBytes("payload.bin", Encoding.UTF8.GetBytes("KERNEL")));

		var system = new SystemBuilder().Build(input, [first, second]);
		system.Add(VirtualFile.FromBytes("system-manifest.txt", Encoding.UTF8.GetBytes(system.ToManifestText())));

		using var output = new MemoryStream();
		ZipPackageWriter.Write(system, output);
		output.Position = 0;
		using var package = new ZipVirtualPackage(output);
		var read = package.ReadContainer();
		var files = read.Commands.OfType<FileCommand>().Where(file => file.Target != null).ToArray();

		Assert.Equal(5, files.Length);
		Assert.Equal("shared.txt", files[0].Target);
		Assert.Equal("SHARED.TXT", files[2].Target);
		Assert.Equal("PAYLOAD.BIN", files[4].Target);
		Assert.Equal("FIRST", Fixtures.ReadAllText(read.GetFile(files[0].Source)));
		Assert.Equal("FIRST", Fixtures.ReadAllText(read.GetFile(files[1].Source)));
		Assert.Equal("SECOND", Fixtures.ReadAllText(read.GetFile(files[2].Source)));
		Assert.Equal("SECOND", Fixtures.ReadAllText(read.GetFile(files[3].Source)));
		Assert.Equal("SECOND", Fixtures.ReadAllText(read.GetFile(files[4].Source)));
		Assert.Equal("SECOND", Fixtures.ReadAllText(read.GetFile(read.GetValue("bootcode"))));
		Assert.Equal("KERNEL", Fixtures.ReadAllText(read.GetFile(read.GetValue("kernel"))));
		Assert.Equal("SECOND", Fixtures.ReadAllText(read.GetFile(files.Last(file => string.Equals(file.Target, "shared.txt", StringComparison.OrdinalIgnoreCase)).Source)));

		output.Position = 0;
		using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
		Assert.NotNull(archive.GetEntry("component-specification-1.txt"));
		Assert.NotNull(archive.GetEntry("component-specification-2.txt"));
	}

	[Fact]
	public void DuplicateSourcesPlaceEachComponentContentAtItsOwnTargets()
	{
		using var firstStream = ComponentZip("file payload.bin shared.txt\nfile payload.bin first.txt\n", ("payload.bin", "FIRST"));
		using var secondStream = ComponentZip("file payload.bin shared.txt\nfile payload.bin second.txt\n", ("payload.bin", "SECOND"));
		using var first = new ZipVirtualPackage(firstStream);
		using var second = new ZipVirtualPackage(secondStream);
		var input = new VirtualContainer();

		input.Add("kernel", "kernel.bin");
		input.Add("platform", "x64");
		input.Add(VirtualFile.FromBytes("kernel.bin", [1]));

		var system = new SystemBuilder().Build(input, [first, second]);
		using var packageStream = new MemoryStream();
		system.Add(VirtualFile.FromBytes("system-manifest.txt", Encoding.UTF8.GetBytes(system.ToManifestText())));
		ZipPackageWriter.Write(system, packageStream);
		packageStream.Position = 0;
		using var package = new ZipVirtualPackage(packageStream);

		using var image = new MemoryStream();
		new ImageBuilder().Build(package.ReadContainer(), new ImageBuilderOptions(), image);
		using var readBack = ImageReadBack.Open(image);

		Assert.Equal("FIRST", Encoding.UTF8.GetString(readBack.ReadFile("first.txt")));
		Assert.Equal("SECOND", Encoding.UTF8.GetString(readBack.ReadFile("second.txt")));
		Assert.Equal("SECOND", Encoding.UTF8.GetString(readBack.ReadFile("shared.txt")));
	}

	[Fact]
	public void DuplicateSourcesWithoutKernelCollisionPreserveBothComponents()
	{
		using var firstStream = ComponentZip("file payload.bin first.txt\n", ("payload.bin", "FIRST"));
		using var secondStream = ComponentZip("file payload.bin second.txt\n", ("payload.bin", "SECOND"));
		using var first = new ZipVirtualPackage(firstStream);
		using var second = new ZipVirtualPackage(secondStream);

		var system = new SystemBuilder().Build(components: [first, second]);
		var files = system.Commands.OfType<FileCommand>().Where(file => file.Target != null).ToArray();

		Assert.Equal(2, files.Length);
		Assert.Equal("payload.bin", files[0].Source);
		Assert.Equal("first.txt", files[0].Target);
		Assert.Equal("second.txt", files[1].Target);
		Assert.NotEqual(files[0].Source, files[1].Source);
		Assert.Equal("FIRST", Fixtures.ReadAllText(system.GetFile(files[0].Source)));
		Assert.Equal("SECOND", Fixtures.ReadAllText(system.GetFile(files[1].Source)));
	}

	[Fact]
	public void SystemManifestIncludesOnlyKernelPairsAndFilesAndCarriesKernelManifestUnchanged()
	{
		const string kernelManifest = "kernel=kernel.bin\nplatform=x64\nfile linked.bin\nmetadata map.txt\nsetting optimization=o9\ncmdline=compiler\n";
		var input = VirtualContainer.FromManifestText(kernelManifest);

		input.Add(VirtualFile.FromBytes("kernel.bin", [1]));
		input.Add(VirtualFile.FromBytes("linked.bin", [2]));
		input.Add(VirtualFile.FromBytes("map.txt", [3]));
		input.Add(VirtualFile.FromBytes("kernel-manifest.txt", Encoding.UTF8.GetBytes(kernelManifest)));

		var system = new SystemBuilder().Build(input);

		Assert.Equal("kernel.bin", system.GetValue("kernel"));
		Assert.Equal("x64", system.GetValue("platform"));
		Assert.Null(system.GetValue("cmdline"));
		Assert.Null(system.GetValue("setting optimization"));
		Assert.DoesNotContain(system.Commands, command => command is MetadataCommand);
		Assert.Contains(system.Commands, command => command is FileCommand file && file.Source == "linked.bin");
		Assert.Equal(kernelManifest, Fixtures.ReadAllText(system.GetFile("kernel-manifest.txt")));
		Assert.NotNull(system.GetFile("map.txt"));
		Assert.True(system.GetFile("kernel-manifest.txt").IsMetadata);
		Assert.True(system.GetFile("map.txt").IsMetadata);
		Assert.False(input.GetFile("kernel-manifest.txt").IsMetadata);
		Assert.Equal("compiler", input.GetValue("cmdline"));
	}

	private static MemoryStream KernelZip(string manifest)
	{
		var stream = new MemoryStream();

		using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
		{
			foreach (var (name, content) in new[] { ("kernel-manifest.txt", manifest), ("kernel.bin", "KERNEL") })
			{
				var entry = archive.CreateEntry(name);
				using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
				writer.Write(content);
			}
		}

		stream.Position = 0;
		return stream;
	}

	[Theory]
	[InlineData("kernel=kernel.bin\n")]
	[InlineData("kernel=kernel.bin\nplatform=\n")]
	public void KernelPackageWithoutPlatformIsRejectedBeforeOptionsOrComponents(string manifest)
	{
		using var stream = KernelZip(manifest);
		using var package = new ZipVirtualPackage(stream);
		using var componentStream = ComponentZip("platform=arm32\n");
		using var component = new ZipVirtualPackage(componentStream);
		var input = package.ReadContainer();

		var exception = Assert.Throws<InvalidOperationException>(() =>
			new SystemBuilder().Build(input, [component], new SystemBuilderOptions { Platform = "x64" }));

		Assert.Contains("platform", exception.Message);
	}

	[Fact]
	public void KernelPackagePlatformWinsOverCommandLinePlatform()
	{
		const string manifest = "kernel=kernel.bin\nplatform=x86\n";
		using var stream = KernelZip(manifest);
		using var package = new ZipVirtualPackage(stream);

		var system = new SystemBuilder().Build(package.ReadContainer(), options: new SystemBuilderOptions { Platform = "x64" });

		Assert.Equal("x86", system.GetValue("platform"));
		Assert.Equal(manifest, Fixtures.ReadAllText(system.GetFile("kernel-manifest.txt")));
	}

	[Fact]
	public void LooseKernelKeepsExplicitAndInferredPlatform()
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel-x86.bin", [1]);
		var inferred = new VirtualContainer();
		var explicitPlatform = new VirtualContainer();
		new KernelFileHandler(path).Apply(inferred);
		new KernelFileHandler(path, "x64").Apply(explicitPlatform);

		Assert.Equal("x86", new SystemBuilder().Build(inferred).GetValue("platform"));
		Assert.Equal("x64", new SystemBuilder().Build(explicitPlatform, options: new SystemBuilderOptions { Platform = "x64" }).GetValue("platform"));
	}
}
