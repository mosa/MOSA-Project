// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.IO.Compression;
using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public class ComposerCliTests
{
	[Theory]
	[InlineData("-unknown")]
	[InlineData("-kernel")]
	public void InvalidArgumentsReturnFailure(string option)
	{
		Assert.Equal(1, Mosa.Tool.Composer.Program.Main([option]));
	}

	[Fact]
	public void OutputAliasWritesSystemPackage()
	{
		using var folder = new TempFolder();
		var kernel = folder.WriteFile("kernel.bin", Fixtures.ElfKernel(1024, 3));
		var output = Path.Combine(folder.Path, "system.zip");

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", kernel, "-output", output]));
		Assert.True(File.Exists(output));
	}

	[Fact]
	public void KernelOptionDoesNotInferSystemStageFromNumberedFiles()
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "kernel.zip");
		var output = Path.Combine(folder.Path, "system.zip");

		using (var archive = ZipFile.Open(input, ZipArchiveMode.Create))
		{
			using (var writer = new StreamWriter(archive.CreateEntry("package-specification.txt").Open()))
				writer.Write("kernel=kernel.bin\nplatform=x86\n");
			using (var writer = new StreamWriter(archive.CreateEntry("package-specification-1.txt").Open()))
				writer.Write("record=prior\n");
			using var kernel = archive.CreateEntry("kernel.bin").Open();
			kernel.Write(Fixtures.ElfKernel(1024, 3));
		}

		Assert.Equal(0, Mosa.Tool.Composer.Program.Main(["-kernel", input, "-o", output]));

		using var result = ZipFile.OpenRead(output);
		Assert.NotNull(result.GetEntry("TEST.TXT"));
		Assert.NotNull(result.GetEntry("package-specification-2.txt"));
		using var reader = new StreamReader(result.GetEntry("package-specification.txt").Open());
		Assert.Equal("x86", VirtualContainer.FromManifestText(reader.ReadToEnd()).GetValue("platform"));
	}

	[Fact]
	public void ImportedPackagePlatformMismatchIsPrintedAndRetained()
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "kernel.zip");
		var output = Path.Combine(folder.Path, "output.zip");

		using (var archive = ZipFile.Open(input, ZipArchiveMode.Create))
		{
			using (var writer = new StreamWriter(archive.CreateEntry("package-specification.txt").Open()))
				writer.Write("kernel=kernel.bin\nplatform=x86\ncmdline=compiler\n");

			using var stream = archive.CreateEntry("kernel.bin").Open();
			stream.Write(Fixtures.ElfKernel(1024, 3));
		}

		var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true, UseShellExecute = false };
		start.ArgumentList.Add(typeof(Mosa.Tool.Composer.Program).Assembly.Location);
		foreach (var argument in new[] { "-kernel", input, "-platform", "x64", "-o", output })
			start.ArgumentList.Add(argument);

		using var process = Process.Start(start);
		var error = process.StandardError.ReadToEnd();
		process.WaitForExit();

		Assert.Equal(0, process.ExitCode);
		Assert.Contains("Warning:", error);
		Assert.Contains("x64", error);
		Assert.Contains("x86", error);

		using var result = ZipFile.OpenRead(output);
		using var reader = new StreamReader(result.GetEntry("package-specification.txt").Open());
		Assert.Equal("x86", VirtualContainer.FromManifestText(reader.ReadToEnd()).GetValue("platform"));
	}
}
