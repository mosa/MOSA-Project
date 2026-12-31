// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Xunit;

namespace Mosa.Utility.Pipeline.xUnit;

public class MetadataPipelineTests
{
	[Fact]
	public void SystemAndImagePackagesCarryMetadataWithoutPlacingItOnTheImage()
	{
		using var folder = new TempFolder();
		var kernelBytes = Fixtures.SeededKernel(1024);
		var kernelManifest = "kernel=kernel-x64.bin\nplatform=x64\nmetadata symbols\\map.txt # map\n";
		var componentSpecification = "file payload.txt\n";
		var imageSpecification = "partition=boot\nfilesystem=fat32\nselect boot\nfile *\n";
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var componentPackage = Path.Combine(folder.Path, "component.zip");
		var systemPackage = Path.Combine(folder.Path, "system.zip");
		var imagePackage = Path.Combine(folder.Path, "result.zip");
		var specificationPath = folder.WriteText("custom-layout.txt", imageSpecification);

		WriteZip(kernelPackage, ("kernel-manifest.txt", Encoding.UTF8.GetBytes(kernelManifest)),
			("kernel-x64.bin", kernelBytes), ("symbols/map.txt", Encoding.UTF8.GetBytes("symbol map")));
		WriteZip(componentPackage, ("component-specification.txt", Encoding.UTF8.GetBytes(componentSpecification)),
			("payload.txt", Encoding.UTF8.GetBytes("payload")));

		Assert.Equal(0, Mosa.Tool.SystemBuilder.Program.Main([kernelPackage, componentPackage, "-o", systemPackage]));

		string systemManifest;
		using (var system = ZipFile.OpenRead(systemPackage))
		{
			Assert.Equal(kernelManifest, ReadText(system, "kernel-manifest.txt"));
			Assert.Equal("symbol map", ReadText(system, "symbols/map.txt"));
			Assert.Equal(componentSpecification, ReadText(system, "component-specification-1.txt"));
			systemManifest = ReadText(system, "system-manifest.txt");
			Assert.Contains("kernel=kernel-x64.bin", systemManifest);
		}

		Assert.Equal(0, Mosa.Tool.ImageBuilder.Program.Main([systemPackage, "-specification", specificationPath, "-o", imagePackage]));

		using var output = ZipFile.OpenRead(imagePackage);
		Assert.Equal(kernelManifest, ReadText(output, "kernel-manifest.txt"));
		Assert.Equal(systemManifest, ReadText(output, "system-manifest.txt"));
		Assert.Equal("symbol map", ReadText(output, "symbols/map.txt"));
		Assert.Equal(componentSpecification, ReadText(output, "component-specification-1.txt"));
		Assert.Equal(imageSpecification, ReadText(output, "custom-layout.txt"));

		var imageManifest = ReadText(output, "image-manifest.txt");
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

		foreach (var name in new[] { "kernel-manifest.txt", "system-manifest.txt", "image-manifest.txt", "symbols/map.txt", "component-specification-1.txt", "custom-layout.txt" })
			Assert.False(readBack.Exists(name), $"Metadata file '{name}' was placed on the image.");
	}

	[Fact]
	public void MissingMetadataReferencedByCarriedManifestFails()
	{
		using var folder = new TempFolder();
		var path = Path.Combine(folder.Path, "system.zip");

		WriteZip(path, ("system-manifest.txt", Encoding.UTF8.GetBytes("kernel=kernel.bin\nplatform=x64\n")),
			("kernel-manifest.txt", Encoding.UTF8.GetBytes("kernel=kernel.bin\nplatform=x64\nmetadata missing.txt\n")),
			("kernel.bin", [1]));

		using var package = new ZipVirtualPackage(path);
		var error = Assert.Throws<InvalidOperationException>(() => package.ReadContainer());
		Assert.Contains("missing.txt", error.Message);
	}

	[Fact]
	public void InMemoryMetadataCommandsRemainRecordsAcrossStages()
	{
		var input = new VirtualContainer();
		input.Add("kernel", "kernel.bin");
		input.Add("platform", "x64");
		input.Add(new MetadataCommand("map.txt"));
		input.Add(VirtualFile.FromBytes("kernel.bin", [1, 2, 3]));
		input.Add(VirtualFile.FromBytes("map.txt", [4, 5, 6]));

		var system = new Mosa.Utility.Pipeline.System.SystemBuilder().Build(input);
		Assert.True(system.GetFile("map.txt").IsMetadata);
		Assert.True(system.GetFile("system-manifest.txt").IsMetadata);
		Assert.False(input.GetFile("map.txt").IsMetadata);

		system.Add(new FileCommand("*"));
		using var image = new MemoryStream();
		var result = new Mosa.Utility.Pipeline.Image.ImageBuilder().Build(system, new(), image);

		Assert.True(result.GetFile("image-manifest.txt").IsMetadata);
		using var readBack = ImageReadBack.Open(image);
		Assert.False(readBack.Exists("map.txt"));
		Assert.False(readBack.Exists("system-manifest.txt"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ExplicitMetadataPlacementOrBootcodeFails(bool bootCode)
	{
		var input = new VirtualContainer();
		input.Add("kernel", "kernel.bin");
		input.Add("platform", "x64");
		input.Add(new MetadataCommand("map.txt"));
		input.Add(VirtualFile.FromBytes("kernel.bin", [1]));
		input.Add(VirtualFile.FromBytes("map.txt", [2]));

		if (bootCode)
			input.Add("bootcode", "map.txt");
		else
			input.Add(new FileCommand("map.txt"));

		using var image = new MemoryStream();
		var error = Assert.Throws<InvalidOperationException>(() => new Mosa.Utility.Pipeline.Image.ImageBuilder().Build(input, new(), image));
		Assert.Contains("metadata file 'map.txt'", error.Message);
		Assert.Equal(0, image.Length);
	}

	[Fact]
	public void ConsumedSpecificationIsCapturedBeforeInjection()
	{
		using var folder = new TempFolder();
		var content = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("partition=boot\r\nfilesystem=fat32\r\n")).ToArray();
		var specificationPath = folder.WriteFile("layout.txt", content);
		var input = new VirtualContainer();
		input.Add("kernel", "kernel.bin");
		input.Add("platform", "x64");
		input.Add(VirtualFile.FromBytes("kernel.bin", [1]));

		using var image = new MemoryStream();
		var result = new Mosa.Utility.Pipeline.Image.ImageBuilder().Build(input,
			new() { SpecificationFile = specificationPath }, image, new ReplaceSpecificationHandler(specificationPath));

		Assert.Equal(content, Fixtures.ReadAllBytes(result.GetFile("layout.txt")));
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
