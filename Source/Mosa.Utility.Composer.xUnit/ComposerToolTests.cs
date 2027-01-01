// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public class ComposerToolTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ImagePackageManifestNamesThePackagedImageAndKernel(bool packageInput)
	{
		using var folder = new TempFolder();
		var kernelName = "kernel-x64.bin";
		var kernelBytes = Fixtures.ElfKernel(1024, 62);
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

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", inputPath, "-image", "output-image.img", "-o", outputPath]));

		using var output = ZipFile.OpenRead(outputPath);
		var manifestEntry = output.GetEntry("image-manifest.txt");
		Assert.NotNull(manifestEntry);

		using var reader = new StreamReader(manifestEntry.Open());
		var manifestText = reader.ReadToEnd();
		var items = SpecificationText.Parse(manifestText).ToList();
		var pairs = items.OfType<NameValueItem>().ToList();
		var imagePair = Assert.Single(pairs, pair => pair.Name == "image");
		var kernelPair = Assert.Single(pairs, pair => pair.Name == "kernel");
		var partitionPair = Assert.Single(pairs, pair => pair.Name == "partition-name-0");

		Assert.Equal("output-image.img", imagePair.Value);
		Assert.True(items.IndexOf(imagePair) < items.IndexOf(partitionPair));

		// The kernel= and platform= pairs follow the image= pair at the front.
		Assert.Equal("kernel", pairs[1].Name);
		Assert.Equal("platform", pairs[2].Name);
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
		var kernelBytes = Fixtures.ElfKernel(1024, 3);
		var inputPath = folder.WriteFile(kernelName, kernelBytes);
		var outputPath = Path.Combine(folder.Path, "output.img");

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", inputPath, "-image", outputPath]));

		using var image = File.OpenRead(outputPath);
		using var readBack = ImageReadBack.Open(image);
		Assert.Equal(kernelBytes, readBack.ReadFile(kernelName));
	}

	[Fact]
	public void ComponentRunStopsAtTheSystemPackage()
	{
		using var folder = new TempFolder();
		var kernelBytes = Fixtures.SeededKernel(1024);
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var componentPackage = Path.Combine(folder.Path, "component.zip");
		var systemPackage = Path.Combine(folder.Path, "system.zip");

		WriteZip(kernelPackage, ("kernel-manifest.txt", "kernel=kernel-x64.bin\nplatform=x64\n"), ("kernel-x64.bin", kernelBytes));
		WriteZip(componentPackage, ("component-specification.txt", "file payload.txt\n"), ("payload.txt", Encoding.UTF8.GetBytes("payload")));

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", kernelPackage, "-o", systemPackage, componentPackage]));

		using var output = ZipFile.OpenRead(systemPackage);
		Assert.NotNull(output.GetEntry("system-manifest.txt"));
		Assert.NotNull(output.GetEntry("kernel-manifest.txt"));
		Assert.NotNull(output.GetEntry("component-specification-1.txt"));
		Assert.NotNull(output.GetEntry("TEST.TXT"));
		Assert.Null(output.GetEntry("image-manifest.txt"));

		// The system manifest leads with the kernel= and platform= pairs.
		var manifestEntry = output.GetEntry("system-manifest.txt");
		using var reader = new StreamReader(manifestEntry.Open());
		var pairs = SpecificationText.Parse(reader.ReadToEnd()).OfType<NameValueItem>().ToList();
		Assert.Equal("kernel", pairs[0].Name);
		Assert.Equal("kernel-x64.bin", pairs[0].Value);
		Assert.Equal("platform", pairs[1].Name);
		Assert.Equal("x64", pairs[1].Value);
	}

	[Fact]
	public void KernelPackagePlatformWinsOverThePlatformOption()
	{
		using var folder = new TempFolder();
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var outputPath = Path.Combine(folder.Path, "output.zip");

		WriteZip(kernelPackage, ("kernel-manifest.txt", "kernel=kernel-x86.bin\nplatform=x86\n"), ("kernel-x86.bin", Fixtures.SeededKernel(1024)));

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", kernelPackage, "-platform", "x64", "-image", "output.img", "-o", outputPath]));

		using var output = ZipFile.OpenRead(outputPath);
		var manifest = VirtualContainer.FromManifestText(ReadText(output, "image-manifest.txt"));
		Assert.Equal("x86", manifest.GetValue("platform"));
		Assert.Equal("mbr", manifest.GetValue("disktype"));
	}

	[Fact]
	public void LooseKernelPlatformMismatchWarnsAndUsesElfMachine()
	{
		using var folder = new TempFolder();
		var inputPath = folder.WriteFile("kernel-x86.bin", Fixtures.ElfKernel(1024, 62));
		var outputPath = Path.Combine(folder.Path, "output.zip");
		var originalError = Console.Error;
		using var capturedError = new StringWriter();

		try
		{
			Console.SetError(capturedError);
			Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", inputPath, "-platform", "x86", "-image", "output.img", "-o", outputPath]));
		}
		finally
		{
			Console.SetError(originalError);
		}

		Assert.Contains("Warning:", capturedError.ToString());
		Assert.Contains("does not match", capturedError.ToString());

		using var output = ZipFile.OpenRead(outputPath);
		var manifest = VirtualContainer.FromManifestText(ReadText(output, "image-manifest.txt"));
		Assert.Equal("x64", manifest.GetValue("platform"));
		Assert.Equal("gpt", manifest.GetValue("disktype"));
	}

	[Fact]
	public void ComponentSpecificationFileIsAComponent()
	{
		using var folder = new TempFolder();
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var systemPackage = Path.Combine(folder.Path, "system.zip");
		var specificationPath = Path.Combine(folder.Path, "component.txt");

		WriteZip(kernelPackage, ("kernel-manifest.txt", "kernel=kernel-x64.bin\nplatform=x64\n"), ("kernel-x64.bin", Fixtures.SeededKernel(1024)));
		folder.WriteFile("payload.txt", Encoding.UTF8.GetBytes("payload"));
		File.WriteAllText(specificationPath, "file payload.txt\n");

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", kernelPackage, "-o", systemPackage, specificationPath]));

		using var output = ZipFile.OpenRead(systemPackage);
		Assert.NotNull(output.GetEntry("component-specification-1.txt"));
		Assert.NotNull(output.GetEntry("payload.txt"));
	}

	[Fact]
	public void ImageWithoutAKernelFailsAtTheImageStageAndRecordsTheError()
	{
		using var folder = new TempFolder();
		var outputPath = Path.Combine(folder.Path, "output.zip");

		// No -kernel: nothing is validated up front; the Image stage
		// fails when it resolves its dependency set (§8.1). The
		// package is still written, carrying the failure as the
		// error.txt metadata record (§5.1) — and no image file.
		Assert.Equal(1, Mosa.Tool.Composer.Program.Main(["-image", "output.img", "-o", outputPath]));

		using var output = ZipFile.OpenRead(outputPath);
		Assert.Null(output.GetEntry("output.img"));
		var error = ReadText(output, "error.txt");
		Assert.Contains("kernel", error);
	}

	[Fact]
	public void ImagePackageFromALooseKernelCarriesSystemAndImageManifestsButNoKernelManifest()
	{
		using var folder = new TempFolder();
		var kernelPath = Path.Combine(folder.Path, "mosa-x86.bin");
		var outputPath = Path.Combine(folder.Path, "output.zip");
		File.WriteAllBytes(kernelPath, Fixtures.ElfKernel(2 * 1024 * 1024, 3));

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", kernelPath, "-image", "output.img", "-o", outputPath]));

		using var output = ZipFile.OpenRead(outputPath);
		Assert.NotNull(output.GetEntry("system-manifest.txt"));
		Assert.NotNull(output.GetEntry("image-manifest.txt"));
		Assert.Null(output.GetEntry("kernel-manifest.txt"));

		// The system manifest captures the container as Stage 2 left
		// it: the kernel and platform pairs and the file commands —
		// no Stage 3 pairs, no image= pair.
		var systemManifest = ReadText(output, "system-manifest.txt");
		Assert.Contains("kernel=mosa-x86.bin", systemManifest);
		Assert.Contains("platform=x86", systemManifest);
		Assert.Contains("file TEST.TXT", systemManifest);
		Assert.DoesNotContain("partition-", systemManifest);
		Assert.DoesNotContain("image=", systemManifest);
	}

	[Fact]
	public void SystemPackageRewriteKeepsItsManifestUnchanged()
	{
		using var folder = new TempFolder();
		var inputPath = Path.Combine(folder.Path, "system.zip");
		var outputPath = Path.Combine(folder.Path, "output.zip");

		var manifest = "# the carried manifest\r\nkernel=mosa.bin\r\nplatform=x86\r\nfile TEST.TXT\r\n";
		WriteZip(inputPath, ("system-manifest.txt", manifest), ("mosa.bin", "kernel"), ("TEST.TXT", "This is a test file."));

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", inputPath, "-o", outputPath]));

		using var output = ZipFile.OpenRead(outputPath);
		var entry = output.GetEntry("system-manifest.txt");
		Assert.NotNull(entry);

		using var memory = new MemoryStream();
		entry.Open().CopyTo(memory);
		Assert.Equal(manifest, Encoding.UTF8.GetString(memory.ToArray()));
	}

	private static void WriteZip(string path, params (string Name, object Content)[] entries)
	{
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

		foreach (var (name, content) in entries)
		{
			var entry = archive.CreateEntry(name);
			using var entryStream = entry.Open();

			switch (content)
			{
				case string text:
					using (var writer = new StreamWriter(entryStream, new UTF8Encoding(false)))
						writer.Write(text);
					break;

				case byte[] bytes:
					entryStream.Write(bytes);
					break;
			}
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
