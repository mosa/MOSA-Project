// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public class MetadataComposerTests
{
	[Fact]
	public void SystemAndImagePackagesCarryMetadataWithoutPlacingItOnTheImage()
	{
		using var folder = new TempFolder();
		var kernelBytes = Fixtures.SeededKernel(1024);
		var kernelManifest = "kernel=kernel-x64.bin\nplatform=x64\nmetadata symbols\\map.txt # map\n";
		var componentSpecification = "file payload.txt\n";
		var imageSpecification = "partition-name-0=boot\npartition-filesystem-0=fat32\nselect 0\nfile *\n";
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var componentPackage = Path.Combine(folder.Path, "component.zip");
		var systemPackage = Path.Combine(folder.Path, "system.zip");
		var imagePackage = Path.Combine(folder.Path, "result.zip");
		var specificationPath = folder.WriteText("custom-layout.txt", imageSpecification);

		WriteZip(kernelPackage, ("package-specification.txt", Encoding.UTF8.GetBytes(kernelManifest)),
			("kernel-x64.bin", kernelBytes), ("symbols/map.txt", Encoding.UTF8.GetBytes("symbol map")));
		WriteZip(componentPackage, ("package-specification.txt", Encoding.UTF8.GetBytes(componentSpecification)),
			("payload.txt", Encoding.UTF8.GetBytes("payload")));

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", kernelPackage, "-o", systemPackage, componentPackage]));

		string systemManifest;
		using (var system = ZipFile.OpenRead(systemPackage))
		{
			Assert.Equal(kernelManifest, ReadText(system, "package-specification-1.txt"));
			Assert.Equal("symbol map", ReadText(system, "symbols/map.txt"));
			Assert.Equal(componentSpecification, ReadText(system, "package-specification-2.txt"));
			systemManifest = ReadText(system, "package-specification.txt");
			Assert.Contains("kernel=kernel-x64.bin", systemManifest);
		}

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", systemPackage, "-image", "result.img", "-specification", specificationPath, "-o", imagePackage]));

		using var output = ZipFile.OpenRead(imagePackage);
		Assert.Equal(kernelManifest, ReadText(output, "package-specification-1.txt"));
		Assert.Equal(componentSpecification, ReadText(output, "package-specification-2.txt"));
		Assert.Equal(systemManifest, ReadText(output, "package-specification-3.txt"));
		Assert.Equal("symbol map", ReadText(output, "symbols/map.txt"));
		Assert.Equal(imageSpecification, ReadText(output, "custom-layout.txt"));

		var imageManifest = ReadText(output, "package-specification.txt");
		var manifest = VirtualContainer.FromManifestText(imageManifest);
		Assert.Equal("result.img", manifest.GetValue("image"));
		Assert.Equal("kernel-x64.bin", manifest.GetValue("kernel"));

		var imageEntry = output.GetEntry(manifest.GetValue("image"));
		Assert.NotNull(imageEntry);

		using var imageStream = imageEntry.Open();
		using var image = new MemoryStream();
		imageStream.CopyTo(image);

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile("kernel-x64.bin"));
		Assert.Equal("payload", Encoding.UTF8.GetString(readBack.ReadFile("payload.txt")));

		foreach (var name in new[] { "package-specification.txt", "package-specification-1.txt", "package-specification-2.txt", "package-specification-3.txt", "symbols/map.txt", "custom-layout.txt" })
			Assert.False(readBack.Exists(name), $"Metadata file '{name}' was placed on the image.");
	}

	[Fact]
	public void KernelPackageBuildsAnImagePackageInOneRun()
	{
		using var folder = new TempFolder();
		var kernelBytes = Fixtures.SeededKernel(1024);
		var kernelManifest = "kernel=kernel-x64.bin\nplatform=x64\nmetadata map.txt # link map\n";
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var imagePackage = Path.Combine(folder.Path, "result.zip");

		WriteZip(kernelPackage, ("package-specification.txt", Encoding.UTF8.GetBytes(kernelManifest)),
			("kernel-x64.bin", kernelBytes), ("map.txt", Encoding.UTF8.GetBytes("link map")));

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", kernelPackage, "-image", "result.img", "-o", imagePackage]));

		using var output = ZipFile.OpenRead(imagePackage);

		// The record set is in the package: the kernel manifest and the
		// file its metadata entry names, unchanged.
		Assert.Equal(kernelManifest, ReadText(output, "package-specification-1.txt"));
		Assert.Equal("link map", ReadText(output, "map.txt"));
		var systemSpecification = VirtualContainer.FromManifestText(ReadText(output, "package-specification-2.txt"));
		Assert.Equal("kernel-x64.bin", systemSpecification.GetValue("kernel"));
		Assert.Equal("x64", systemSpecification.GetValue("platform"));
		Assert.Contains(systemSpecification.Commands.OfType<FileCommand>(), command => command.Source == "TEST.TXT");
		Assert.Null(output.GetEntry("package-specification-3.txt"));

		var imageManifest = ReadText(output, "package-specification.txt");
		var manifest = VirtualContainer.FromManifestText(imageManifest);
		Assert.Equal("result.img", manifest.GetValue("image"));
		Assert.Equal("kernel-x64.bin", manifest.GetValue("kernel"));
		Assert.Equal("x64", manifest.GetValue("platform"));

		var imageEntry = output.GetEntry("result.img");
		Assert.NotNull(imageEntry);

		using var imageStream = imageEntry.Open();
		using var image = new MemoryStream();
		imageStream.CopyTo(image);

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile("kernel-x64.bin"));

		// None of the record set is on the image.
		foreach (var name in new[] { "package-specification.txt", "package-specification-1.txt", "package-specification-2.txt", "map.txt" })
			Assert.False(readBack.Exists(name), $"Metadata file '{name}' was placed on the image.");
	}

	[Fact]
	public void MissingMetadataReferencedByCarriedManifestFails()
	{
		using var folder = new TempFolder();
		var path = Path.Combine(folder.Path, "system.zip");

		WriteZip(path, ("package-specification.txt", Encoding.UTF8.GetBytes("kernel=kernel.bin\nplatform=x64\n")),
			("package-specification-1.txt", Encoding.UTF8.GetBytes("kernel=kernel.bin\nplatform=x64\nmetadata missing.txt\n")),
			("kernel.bin", [1]));

		using var package = new ZipVirtualPackage(path);
		var error = Assert.Throws<InvalidOperationException>(() => package.ReadContainer());
		Assert.Contains("missing.txt", error.Message);
	}

	[Fact]
	public void InMemoryMetadataCommandsRemainRecordsAcrossStages()
	{
		var container = new VirtualContainer();
		container.Add("kernel", "kernel.bin");
		container.Add("platform", "x64");
		container.Add(new MetadataCommand("map.txt"));
		container.Add(VirtualFile.FromBytes("kernel.bin", [1, 2, 3]));
		container.Add(VirtualFile.FromBytes("map.txt", [4, 5, 6]));

		new Mosa.Utility.Composer.System.SystemBuilder().Build(container);
		Assert.True(container.GetFile("map.txt").IsMetadata);

		container.CreateManifest("package-specification.txt");
		Assert.True(container.GetFile("package-specification.txt").IsMetadata);

		container.Add(new FileCommand("*"));
		using var image = new MemoryStream();
		new Mosa.Utility.Composer.Image.ImageBuilder().Build(container, null, image);

		container.CreateManifest("package-specification.txt");
		Assert.True(container.GetFile("package-specification.txt").IsMetadata);
		using var readBack = ImageReadBack.Open(image);
		Assert.False(readBack.Exists("map.txt"));
		Assert.False(readBack.Exists("package-specification.txt"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ExplicitMetadataPlacementOrBootcodeFails(bool bootCode)
	{
		var container = new VirtualContainer();
		container.Add("kernel", "kernel.bin");
		container.Add("platform", "x64");
		container.Add(new MetadataCommand("map.txt"));
		container.Add(VirtualFile.FromBytes("kernel.bin", [1]));
		container.Add(VirtualFile.FromBytes("map.txt", [2]));

		if (bootCode)
			container.Add("bootcode", "map.txt");
		else
			container.Add(new FileCommand("map.txt"));

		using var image = new MemoryStream();
		var error = Assert.Throws<InvalidOperationException>(() => new Mosa.Utility.Composer.Image.ImageBuilder().Build(container, null, image));
		Assert.Contains("metadata file 'map.txt'", error.Message);
		Assert.Equal(0, image.Length);
	}

	[Fact]
	public void ConsumedSpecificationIsCapturedBeforeInjection()
	{
		using var folder = new TempFolder();
		var content = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("partition-name-0=boot\r\npartition-filesystem-0=fat32\r\n")).ToArray();
		var specificationPath = folder.WriteFile("layout.txt", content);
		var container = new VirtualContainer();
		container.Add("kernel", "kernel.bin");
		container.Add("platform", "x64");
		container.Add(VirtualFile.FromBytes("kernel.bin", [1]));

		using var image = new MemoryStream();
		new Mosa.Utility.Composer.Image.ImageBuilder().Build(container,
			new SpecificationVirtualPackage(specificationPath), image, new ReplaceSpecificationHandler(specificationPath));

		Assert.Equal(content, Fixtures.ReadAllBytes(container.GetFile("layout.txt")));
	}

	private sealed class ReplaceSpecificationHandler(string path) : ContainerHandler
	{
		public override void Apply(VirtualContainer container) => File.WriteAllText(path, "changed");
	}

	private static void WriteZip(string path, params (string Name, byte[] Bytes)[] files)
	{
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

		foreach (var (name, bytes) in files)
		{
			using var entry = archive.CreateEntry(name).Open();
			entry.Write(bytes);
		}
	}

	private static string ReadText(ZipArchive archive, string name)
	{
		var entry = archive.GetEntry(name);
		Assert.NotNull(entry);

		using var reader = new StreamReader(entry.Open());
		return reader.ReadToEnd();
	}
}
