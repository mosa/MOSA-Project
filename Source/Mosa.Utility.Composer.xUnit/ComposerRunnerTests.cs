// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public class ComposerRunnerTests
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

		Assert.True(new ComposerRunner().Run(new() { Kernel = inputPath, Image = "output-image.img", Output = outputPath }).Success);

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

		Assert.True(new ComposerRunner().Run(new() { Kernel = inputPath, Image = outputPath }).Success);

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

		var options = new ComposerRunOptions { Kernel = kernelPackage, Output = systemPackage };
		options.Components.Add(componentPackage);
		Assert.True(new ComposerRunner().Run(options).Success);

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

		var result = new ComposerRunner().Run(new() { Kernel = kernelPackage, Platform = "x64", Image = "output.img", Output = outputPath });
		Assert.True(result.Success);
		var warning = Assert.Single(result.Warnings);
		Assert.Contains("x64", warning);
		Assert.Contains("x86", warning);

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
		var result = new ComposerRunner().Run(new() { Kernel = inputPath, Platform = "x86", Image = "output.img", Output = outputPath });

		Assert.True(result.Success);
		Assert.Contains("does not match", Assert.Single(result.Warnings));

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

		var options = new ComposerRunOptions { Kernel = kernelPackage, Output = systemPackage };
		options.Components.Add(specificationPath);
		Assert.True(new ComposerRunner().Run(options).Success);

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
		var result = new ComposerRunner().Run(new() { Image = "output.img", Output = outputPath });
		Assert.False(result.Success);
		Assert.Contains("kernel", result.Error.Message);
		Assert.Null(result.PackageError);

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

		Assert.True(new ComposerRunner().Run(new() { Kernel = kernelPath, Image = "output.img", Output = outputPath }).Success);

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

		Assert.True(new ComposerRunner().Run(new() { Kernel = inputPath, Output = outputPath }).Success);

		using var output = ZipFile.OpenRead(outputPath);
		var entry = output.GetEntry("system-manifest.txt");
		Assert.NotNull(entry);

		using var memory = new MemoryStream();
		entry.Open().CopyTo(memory);
		Assert.Equal(manifest, Encoding.UTF8.GetString(memory.ToArray()));
	}

	[Fact]
	public void InjectionRunsAfterSpecificationAndIsIncludedInImageAndManifest()
	{
		using var folder = new TempFolder();
		var kernel = folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 3));
		var specification = folder.WriteText("image.txt", "disktype=gpt\ndisksize=40M\npartition-name-0=boot\npartition-size-0=auto\npartition-filesystem-0=fat32\n");
		using var image = new MemoryStream();
		using var package = new MemoryStream();
		var injection = new TestInjection();
		var result = new ComposerRunner().Run(new() { Kernel = kernel, Specification = specification, Image = "output.img", ImageOutput = image, PackageOutput = package, ImageInjection = injection });

		Assert.True(result.Success, result.Error?.ToString());
		Assert.Equal("gpt", injection.PreviousDiskType);
		Assert.True(image.CanWrite);
		Assert.True(package.CanWrite);
		image.Position = 0;
		using (var readBack = ImageReadBack.Open(image))
			Assert.Equal(Encoding.UTF8.GetBytes("injected"), readBack.ReadFile("INJECT.TXT"));

		package.Position = 0;
		using var archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
		var imageManifest = ReadText(archive, "image-manifest.txt");
		var systemManifest = ReadText(archive, "system-manifest.txt");
		Assert.Contains("disktype=mbr", imageManifest);
		Assert.Contains("INJECT.TXT", imageManifest);
		Assert.DoesNotContain("INJECT.TXT", systemManifest);
	}

	[Fact]
	public void WarningSurvivesLaterFailureAndFailurePackageUsesCallerStream()
	{
		using var folder = new TempFolder();
		var kernel = folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 62));
		using var output = new MemoryStream();
		var result = new ComposerRunner().Run(new() { Kernel = kernel, Platform = "x86", Image = "output.img", Specification = Path.Combine(folder.Path, "missing.txt"), PackageOutput = output });

		Assert.False(result.Success);
		Assert.Contains("does not match", Assert.Single(result.Warnings));
		Assert.IsType<FileNotFoundException>(result.Error);
		Assert.Null(result.PackageError);
		Assert.True(output.CanWrite);
		output.Position = 0;
		using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
		Assert.Equal(result.Error.Message, ReadText(archive, "error.txt"));
		Assert.NotNull(archive.GetEntry("system-manifest.txt"));
	}

	[Fact]
	public void FailureToWriteFailurePackageIsReportedAlongsideOriginalError()
	{
		using var folder = new TempFolder();
		var result = new ComposerRunner().Run(new() { Image = "output.img", Output = Path.Combine(folder.Path, "missing", "output.zip") });

		Assert.False(result.Success);
		Assert.Contains("kernel", result.Error.Message);
		Assert.NotNull(result.PackageError);
	}

	[Fact]
	public void PartialNonSeekablePackageFailureIsReportedWithoutRetry()
	{
		using var output = new FailingOutput();
		var result = new ComposerRunner().Run(new() { PackageOutput = output });

		Assert.False(result.Success);
		Assert.IsType<IOException>(result.Error);
		Assert.Contains("non-seekable", result.PackageError.Message);
	}

	[Theory]
	[InlineData("kernel-manifest.txt")]
	[InlineData("system-manifest.txt")]
	public void ManifestFileCanBeUsedAsKernelInput(string name)
	{
		using var folder = new TempFolder();
		folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 3));
		var manifest = folder.WriteText(name, "kernel=kernel.bin\nplatform=x86\n");
		using var output = new MemoryStream();
		var result = new ComposerRunner().Run(new() { Kernel = manifest, PackageOutput = output });

		Assert.True(result.Success, result.Error?.ToString());
		output.Position = 0;
		using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
		Assert.NotNull(archive.GetEntry("kernel.bin"));
		Assert.NotNull(archive.GetEntry("system-manifest.txt"));
	}

	[Theory]
	[InlineData("kernel-manifest.txt", false, "x64", true)]
	[InlineData("system-manifest.txt", false, "x64", true)]
	[InlineData("kernel-manifest.txt", true, "x64", true)]
	[InlineData("system-manifest.txt", true, "x64", true)]
	[InlineData("kernel-manifest.txt", true, "X86", false)]
	[InlineData("system-manifest.txt", false, null, false)]
	public void ImportedPlatformAdvisoryReportsOnlyMismatches(string manifestName, bool zip, string suppliedPlatform, bool expectWarning)
	{
		using var folder = new TempFolder();
		var manifestText = "kernel=kernel.bin\nplatform=x86\n";
		string input;

		if (zip)
		{
			input = Path.Combine(folder.Path, "input.zip");
			WriteZip(input, (manifestName, manifestText), ("kernel.bin", Fixtures.ElfKernel(1024, 3)));
		}
		else
		{
			folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 3));
			input = folder.WriteText(manifestName, manifestText);
		}

		using var output = new MemoryStream();
		var result = new ComposerRunner().Run(new() { Kernel = input, Platform = suppliedPlatform, PackageOutput = output });

		Assert.True(result.Success, result.Error?.ToString());

		if (expectWarning)
		{
			var warning = Assert.Single(result.Warnings);
			Assert.Contains("x64", warning);
			Assert.Contains("x86", warning);
		}
		else
			Assert.Empty(result.Warnings);

		output.Position = 0;
		using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
		var manifest = VirtualContainer.FromManifestText(ReadText(archive, "system-manifest.txt"));
		Assert.Equal("x86", manifest.GetValue("platform"));
	}

	[Fact]
	public void ImportedPlatformWarningSurvivesLaterStageFailure()
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "input.zip");
		WriteZip(input, ("kernel-manifest.txt", "kernel=kernel.bin\nplatform=x86\n"), ("kernel.bin", Fixtures.ElfKernel(1024, 3)));
		using var output = new MemoryStream();
		var result = new ComposerRunner().Run(new() { Kernel = input, Platform = "x64", Image = "image.img", Specification = Path.Combine(folder.Path, "missing.txt"), PackageOutput = output });

		Assert.False(result.Success);
		Assert.IsType<FileNotFoundException>(result.Error);
		Assert.Contains("x86", Assert.Single(result.Warnings));
		Assert.Null(result.PackageError);
	}

	[Fact]
	public void MissingImportedPlatformIsNotReplacedByAdvisory()
	{
		using var folder = new TempFolder();
		folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 3));
		var input = folder.WriteText("system-manifest.txt", "kernel=kernel.bin\n");
		var result = new ComposerRunner().Run(new() { Kernel = input, Platform = "x86", Image = Path.Combine(folder.Path, "image.img") });

		Assert.False(result.Success);
		Assert.Contains("platform", result.Error.Message);
		Assert.Empty(result.Warnings);
	}

	private sealed class FailingOutput : Stream
	{
		public override bool CanRead => false;
		public override bool CanSeek => false;
		public override bool CanWrite => true;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Output failed.");
	}

	private sealed class TestInjection : ContainerHandler
	{
		public string PreviousDiskType { get; private set; }

		public override void Apply(VirtualContainer container)
		{
			PreviousDiskType = container.GetValue("disktype");
			container.Add("disktype", "mbr");
			container.Add(VirtualFile.FromBytes("INJECT.TXT", Encoding.UTF8.GetBytes("injected")));
			container.Add(new FileCommand("INJECT.TXT", null));
		}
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
