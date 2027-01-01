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
			var manifest = archive.CreateEntry("package-specification.txt");

			using (var writer = new StreamWriter(manifest.Open(), new UTF8Encoding(false)))
				writer.Write($"kernel={kernelName}\nplatform=x64\nfile TEST.TXT\n");

			var kernel = archive.CreateEntry(kernelName);

			using (var kernelStream = kernel.Open())
				kernelStream.Write(kernelBytes);

			using var testFile = archive.CreateEntry("TEST.TXT").Open();
			testFile.Write(Encoding.UTF8.GetBytes("This is a test file."));
		}

		Assert.True(new ComposerRunner().Run(new() { Kernel = inputPath, Image = "output-image.img", Output = outputPath }).Success);

		using var output = ZipFile.OpenRead(outputPath);
		var manifestEntry = output.GetEntry("package-specification.txt");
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

		WriteZip(kernelPackage, ("package-specification.txt", "kernel=kernel-x64.bin\nplatform=x64\ncmdline=compiler\n"), ("kernel-x64.bin", kernelBytes));
		WriteZip(componentPackage, ("package-specification.txt", "file payload.txt\n"), ("payload.txt", Encoding.UTF8.GetBytes("payload")));

		var options = new ComposerRunOptions { Kernel = kernelPackage, Output = systemPackage };
		options.Components.Add(componentPackage);
		Assert.True(new ComposerRunner().Run(options).Success);

		using var output = ZipFile.OpenRead(systemPackage);
		Assert.NotNull(output.GetEntry("package-specification.txt"));
		Assert.NotNull(output.GetEntry("package-specification-1.txt"));
		Assert.NotNull(output.GetEntry("package-specification-2.txt"));
		Assert.NotNull(output.GetEntry("TEST.TXT"));

		// The system specification leads with the kernel= and platform= pairs.
		var manifestEntry = output.GetEntry("package-specification.txt");
		using var reader = new StreamReader(manifestEntry.Open());
		var pairs = SpecificationText.Parse(reader.ReadToEnd()).OfType<NameValueItem>().ToList();
		Assert.Equal("kernel", pairs[0].Name);
		Assert.Equal("kernel-x64.bin", pairs[0].Value);
		Assert.Equal("platform", pairs[1].Name);
		Assert.Equal("x64", pairs[1].Value);
	}

	[Fact]
	public void MinimalKernelPackageRunsSystemStageAndIncludesComponent()
	{
		using var folder = new TempFolder();
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var componentPackage = Path.Combine(folder.Path, "component.zip");
		var systemPackage = Path.Combine(folder.Path, "system.zip");

		WriteZip(kernelPackage, ("package-specification.txt", "kernel=kernel.bin\nplatform=x64\nfile TEST.TXT\n"),
			("kernel.bin", Fixtures.SeededKernel(1024)), ("TEST.TXT", "kernel test file"));
		WriteZip(componentPackage, ("package-specification.txt", "file payload.txt\n"), ("payload.txt", Encoding.UTF8.GetBytes("component")));

		var options = new ComposerRunOptions { Kernel = kernelPackage, Output = systemPackage };
		options.Components.Add(componentPackage);
		var result = new ComposerRunner().Run(options);

		Assert.True(result.Success, result.Error?.ToString());
		using var output = ZipFile.OpenRead(systemPackage);
		Assert.NotNull(output.GetEntry("TEST.TXT"));
		Assert.NotNull(output.GetEntry("payload.txt"));
		Assert.NotNull(output.GetEntry("package-specification-1.txt"));
		Assert.NotNull(output.GetEntry("package-specification-2.txt"));
		Assert.Contains("kernel=kernel.bin", ReadText(output, "package-specification.txt"));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public void NumberedKernelInputAlwaysRunsSystemStage(bool explicitKernel, bool withComponent)
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "kernel.zip");
		var component = Path.Combine(folder.Path, "component.zip");
		var specification = "kernel=kernel.bin\nplatform=x86\n";
		WriteZip(input, ("package-specification.txt", specification), ("package-specification-1.txt", "record=prior\n"),
			("kernel.bin", Fixtures.ElfKernel(1024, 3)));
		WriteZip(component, ("package-specification.txt", "file payload.txt\n"), ("payload.txt", "component"));

		using var output = new MemoryStream();
		var options = new ComposerRunOptions { Kernel = input, Platform = "x64", PackageOutput = output };

		if (explicitKernel)
			options.InputStage = ComposerInputStage.Kernel;
		if (withComponent)
			options.Components.Add(component);

		var result = new ComposerRunner().Run(options);

		Assert.True(result.Success, result.Error?.ToString());
		Assert.Contains("x86", Assert.Single(result.Warnings));
		output.Position = 0;
		using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
		Assert.Equal("record=prior\n", ReadText(archive, "package-specification-1.txt"));
		Assert.Equal(specification, ReadText(archive, "package-specification-2.txt"));
		Assert.Equal("This is a test file.", ReadText(archive, "TEST.TXT"));
		Assert.Equal("x86", VirtualContainer.FromManifestText(ReadText(archive, "package-specification.txt")).GetValue("platform"));

		if (withComponent)
		{
			Assert.Equal("component", ReadText(archive, "payload.txt"));
			Assert.NotNull(archive.GetEntry("package-specification-3.txt"));
		}
	}

	[Fact]
	public void NumberedKernelInputStillRequiresItsOwnPlatform()
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "kernel.zip");
		WriteZip(input, ("package-specification.txt", "kernel=kernel.bin\n"),
			("package-specification-1.txt", "platform=x86\n"), ("kernel.bin", Fixtures.ElfKernel(1024, 3)));

		var result = new ComposerRunner().Run(new() { Kernel = input, Platform = "x86" });

		Assert.False(result.Success);
		Assert.Contains("platform", result.Error.Message);
	}

	[Fact]
	public void ExplicitSystemImageReuseDoesNotRunSystemBuilderEvenWithKernelDetails()
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "system.zip");
		var specification = "kernel=kernel.bin\nplatform=x86\ncmdline=compiler\nfile TEST.TXT\n";
		WriteZip(input, ("package-specification.txt", specification), ("package-specification-1.txt", "record=prior\n"),
			("kernel.bin", Fixtures.ElfKernel(1024, 3)), ("TEST.TXT", "system content"));
		using var image = new MemoryStream();
		using var package = new MemoryStream();

		var result = new ComposerRunner().Run(new() { Kernel = input, InputStage = ComposerInputStage.System,
			Platform = "x64", Image = "image.img", ImageOutput = image, PackageOutput = package });

		Assert.True(result.Success, result.Error?.ToString());
		Assert.Contains("x86", Assert.Single(result.Warnings));
		image.Position = 0;
		using (var readBack = ImageReadBack.Open(image))
			Assert.Equal(Encoding.UTF8.GetBytes("system content"), readBack.ReadFile("TEST.TXT"));

		package.Position = 0;
		using var archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
		Assert.Equal("record=prior\n", ReadText(archive, "package-specification-1.txt"));
		Assert.Equal(specification, ReadText(archive, "package-specification-2.txt"));
		var manifest = VirtualContainer.FromManifestText(ReadText(archive, "package-specification.txt"));
		Assert.Equal("x86", manifest.GetValue("platform"));
		Assert.Equal("mbr", manifest.GetValue("disktype"));
	}

	[Fact]
	public void ExplicitSystemStagePreservesAnAmbiguousSystemSpecification()
	{
		using var folder = new TempFolder();
		var inputPath = Path.Combine(folder.Path, "system.zip");
		var outputPath = Path.Combine(folder.Path, "rewritten.zip");
		var specification = "kernel=kernel.bin\nplatform=x64\nfile TEST.TXT\n";
		WriteZip(inputPath, ("package-specification.txt", specification),
			("kernel.bin", Fixtures.SeededKernel(1024)), ("TEST.TXT", "system test file"));

		var result = new ComposerRunner().Run(new() { Kernel = inputPath, InputStage = ComposerInputStage.System, Output = outputPath });

		Assert.True(result.Success, result.Error?.ToString());
		using var output = ZipFile.OpenRead(outputPath);
		Assert.Equal(specification, ReadText(output, "package-specification.txt"));
		Assert.Null(output.GetEntry("package-specification-1.txt"));
	}

	[Fact]
	public void ExplicitSystemStageRejectsComponentsInsteadOfIgnoringThem()
	{
		using var folder = new TempFolder();
		var inputPath = Path.Combine(folder.Path, "system.zip");
		var componentPath = Path.Combine(folder.Path, "component.zip");
		WriteZip(inputPath, ("package-specification.txt", "kernel=kernel.bin\nplatform=x64\n"), ("kernel.bin", Fixtures.SeededKernel(1024)));
		WriteZip(componentPath, ("package-specification.txt", string.Empty));
		var options = new ComposerRunOptions { Kernel = inputPath, InputStage = ComposerInputStage.System };
		options.Components.Add(componentPath);

		var result = new ComposerRunner().Run(options);

		Assert.False(result.Success);
		Assert.Contains("Component inputs cannot be combined", result.Error.Message);
	}

	[Fact]
	public void ImageSpecificationInputIsNotTreatedAsASystemPackage()
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "image-package.zip");
		WriteZip(input, ("package-specification.txt", "kernel=kernel.bin\nplatform=x64\nimage=disk.img\n"),
			("kernel.bin", Fixtures.SeededKernel(1024)), ("disk.img", new byte[] { 1, 2, 3 }));

		var result = new ComposerRunner().Run(new() { Kernel = input, Image = Path.Combine(folder.Path, "rebuilt.img") });

		Assert.False(result.Success);
		Assert.Contains("image package", result.Error.Message);
	}

	[Fact]
	public void KernelPackagePlatformWinsOverThePlatformOption()
	{
		using var folder = new TempFolder();
		var kernelPackage = Path.Combine(folder.Path, "kernel.zip");
		var outputPath = Path.Combine(folder.Path, "output.zip");

		WriteZip(kernelPackage, ("package-specification.txt", "kernel=kernel-x86.bin\nplatform=x86\ncmdline=compiler\n"), ("kernel-x86.bin", Fixtures.SeededKernel(1024)));

		var result = new ComposerRunner().Run(new() { Kernel = kernelPackage, Platform = "x64", Image = "output.img", Output = outputPath });
		Assert.True(result.Success);
		var warning = Assert.Single(result.Warnings);
		Assert.Contains("x64", warning);
		Assert.Contains("x86", warning);

		using var output = ZipFile.OpenRead(outputPath);
		var manifest = VirtualContainer.FromManifestText(ReadText(output, "package-specification.txt"));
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
		var manifest = VirtualContainer.FromManifestText(ReadText(output, "package-specification.txt"));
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

		WriteZip(kernelPackage, ("package-specification.txt", "kernel=kernel-x64.bin\nplatform=x64\ncmdline=compiler\n"), ("kernel-x64.bin", Fixtures.SeededKernel(1024)));
		folder.WriteFile("payload.txt", Encoding.UTF8.GetBytes("payload"));
		File.WriteAllText(specificationPath, "file payload.txt\n");

		var options = new ComposerRunOptions { Kernel = kernelPackage, Output = systemPackage };
		options.Components.Add(specificationPath);
		Assert.True(new ComposerRunner().Run(options).Success);

		using var output = ZipFile.OpenRead(systemPackage);
		Assert.NotNull(output.GetEntry("package-specification-1.txt"));
		Assert.NotNull(output.GetEntry("package-specification-2.txt"));
		Assert.NotNull(output.GetEntry("payload.txt"));
	}

	[Fact]
	public void ImageWithoutAKernelFailsAtTheImageStageAndRecordsTheError()
	{
		using var folder = new TempFolder();
		var outputPath = Path.Combine(folder.Path, "output.zip");

		// No -kernel: nothing is validated up front; the Image stage
		// fails when it resolves its dependency set (�8.1). The
		// package is still written, carrying the failure as the
		// error.txt metadata record (�5.1) � and no image file.
		var result = new ComposerRunner().Run(new() { Image = "output.img", Output = outputPath });
		Assert.False(result.Success);
		Assert.Contains("kernel", result.Error.Message);
		Assert.Null(result.PackageError);

		using var output = ZipFile.OpenRead(outputPath);
		Assert.Null(output.GetEntry("output.img"));
		Assert.NotNull(output.GetEntry("package-specification.txt"));
		var error = ReadText(output, "error.txt");
		Assert.Contains("kernel", error);
	}

	[Fact]
	public void ImagePackageFromALooseKernelCarriesSystemAndImageSpecifications()
	{
		using var folder = new TempFolder();
		var kernelPath = Path.Combine(folder.Path, "mosa-x86.bin");
		var outputPath = Path.Combine(folder.Path, "output.zip");
		File.WriteAllBytes(kernelPath, Fixtures.ElfKernel(2 * 1024 * 1024, 3));

		Assert.True(new ComposerRunner().Run(new() { Kernel = kernelPath, Image = "output.img", Output = outputPath }).Success);

		using var output = ZipFile.OpenRead(outputPath);
		Assert.NotNull(output.GetEntry("package-specification.txt"));
		Assert.NotNull(output.GetEntry("package-specification-1.txt"));

		// The carried system specification captures the container as Stage 2 left
		// it: the kernel and platform pairs and the file commands �
		// no Stage 3 pairs, no image= pair.
		var systemSpecification = ReadText(output, "package-specification-1.txt");
		Assert.Contains("kernel=mosa-x86.bin", systemSpecification);
		Assert.Contains("platform=x86", systemSpecification);
		Assert.Contains("file TEST.TXT", systemSpecification);
		Assert.DoesNotContain("partition-", systemSpecification);
		Assert.DoesNotContain("image=", systemSpecification);
	}

	[Fact]
	public void SystemPackageRewriteKeepsItsSpecificationUnchanged()
	{
		using var folder = new TempFolder();
		var inputPath = Path.Combine(folder.Path, "system.zip");
		var outputPath = Path.Combine(folder.Path, "output.zip");

		var manifest = "# the carried manifest\r\nkernel=mosa.bin\r\nplatform=x86\r\nfile TEST.TXT\r\n";
		WriteZip(inputPath, ("package-specification.txt", manifest), ("mosa.bin", "kernel"), ("TEST.TXT", "This is a test file."));

		Assert.True(new ComposerRunner().Run(new() { Kernel = inputPath, InputStage = ComposerInputStage.System, Output = outputPath }).Success);

		using var output = ZipFile.OpenRead(outputPath);
		var entry = output.GetEntry("package-specification.txt");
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
		var imageManifest = ReadText(archive, "package-specification.txt");
		var systemManifest = ReadText(archive, "package-specification-1.txt");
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
		Assert.NotNull(archive.GetEntry("package-specification.txt"));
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

	[Fact]
	public void SpecificationFileCanBeUsedAsKernelInput()
	{
		using var folder = new TempFolder();
		folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 3));
		var manifest = folder.WriteText("kernel-input.txt", "kernel=kernel.bin\nplatform=x86\ncmdline=compiler\n");
		using var output = new MemoryStream();
		var result = new ComposerRunner().Run(new() { Kernel = manifest, PackageOutput = output });

		Assert.True(result.Success, result.Error?.ToString());
		output.Position = 0;
		using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
		Assert.NotNull(archive.GetEntry("kernel.bin"));
		Assert.NotNull(archive.GetEntry("package-specification.txt"));
		Assert.NotNull(archive.GetEntry("package-specification-1.txt"));
	}

	[Theory]
	[InlineData(true, false, "x64", true)]
	[InlineData(false, false, "x64", true)]
	[InlineData(true, true, "x64", true)]
	[InlineData(false, true, "x64", true)]
	[InlineData(true, true, "X86", false)]
	[InlineData(false, false, null, false)]
	public void ImportedPlatformAdvisoryReportsOnlyMismatches(bool kernelSpecification, bool zip, string suppliedPlatform, bool expectWarning)
	{
		using var folder = new TempFolder();
		var manifestText = "kernel=kernel.bin\nplatform=x86\n" + (kernelSpecification ? "cmdline=compiler\n" : "file TEST.TXT\n");
		string input;

		if (zip)
		{
			input = Path.Combine(folder.Path, "input.zip");
			WriteZip(input, ("package-specification.txt", manifestText), ("kernel.bin", Fixtures.ElfKernel(1024, 3)),
				(kernelSpecification ? "unused" : "TEST.TXT", kernelSpecification ? Array.Empty<byte>() : Encoding.UTF8.GetBytes("This is a test file.")));
		}
		else
		{
			folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 3));
			input = folder.WriteText("package-specification.txt", manifestText);

			if (!kernelSpecification)
				folder.WriteText("TEST.TXT", "This is a test file.");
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
		var manifest = VirtualContainer.FromManifestText(ReadText(archive, "package-specification.txt"));
		Assert.Equal("x86", manifest.GetValue("platform"));
		Assert.NotNull(archive.GetEntry("TEST.TXT"));
	}

	[Fact]
	public void ImportedPlatformWarningSurvivesLaterStageFailure()
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "input.zip");
		WriteZip(input, ("package-specification.txt", "kernel=kernel.bin\nplatform=x86\n"), ("kernel.bin", Fixtures.ElfKernel(1024, 3)));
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
		var input = folder.WriteText("package-specification.txt", "kernel=kernel.bin\n");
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
