// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Xunit;

namespace Mosa.Utility.Pipeline.xUnit;

public class ImageBuilderToolTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ImagePackageManifestNamesThePackagedImageAndKernel(bool packageInput)
	{
		using var folder = new TempFolder();
		var kernelName = "kernel-x64.bin";
		var kernelBytes = Fixtures.SeededKernel(1024);
		var inputPath = folder.WriteFile(kernelName, kernelBytes);
		var outputPath = Path.Combine(folder.Path, "output-image.zip");

		if (packageInput)
		{
			inputPath = Path.Combine(folder.Path, "system.zip");

			using var stream = File.Create(inputPath);
			using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
			var manifest = archive.CreateEntry("system-manifest.txt");

			using (var writer = new StreamWriter(manifest.Open(), new UTF8Encoding(false)))
				writer.Write($"kernel={kernelName}\nplatform=x64\nimage=old.img\n");

			var kernel = archive.CreateEntry(kernelName);

			using var kernelStream = kernel.Open();
			kernelStream.Write(kernelBytes);
		}

		Assert.Equal(0, Mosa.Tool.ImageBuilder.Program.Main([inputPath, "-o", outputPath]));

		using var output = ZipFile.OpenRead(outputPath);
		var manifestEntry = output.GetEntry("image-manifest.txt");
		Assert.NotNull(manifestEntry);

		using var reader = new StreamReader(manifestEntry.Open());
		var manifestText = reader.ReadToEnd();
		var items = SpecificationText.Parse(manifestText).ToList();
		var imagePair = Assert.Single(items.OfType<KeyValueItem>(), pair => pair.Key == "image");
		var kernelPair = Assert.Single(items.OfType<KeyValueItem>(), pair => pair.Key == "kernel");
		var partitionPair = Assert.Single(items.OfType<KeyValueItem>(), pair => pair.Key == "partition");

		Assert.Equal("output-image.img", imagePair.Value);
		Assert.True(items.IndexOf(imagePair) < items.IndexOf(partitionPair));
		Assert.Equal(kernelName, kernelPair.Value);

		var imageEntry = output.GetEntry(imagePair.Value);
		Assert.NotNull(imageEntry);

		using var imageStream = imageEntry.Open();
		using var image = new MemoryStream();
		imageStream.CopyTo(image);

		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile(kernelPair.Value));
	}

	[Fact]
	public void LooseImageOutputContainsKernel()
	{
		using var folder = new TempFolder();
		var kernelName = "kernel-x86.bin";
		var kernelBytes = Fixtures.SeededKernel(1024);
		var inputPath = folder.WriteFile(kernelName, kernelBytes);
		var outputPath = Path.Combine(folder.Path, "output.img");

		Assert.Equal(0, Mosa.Tool.ImageBuilder.Program.Main([inputPath, "-o", outputPath]));

		using var image = File.OpenRead(outputPath);
		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile(kernelName));
	}
}
