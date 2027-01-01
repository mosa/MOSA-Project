// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public class VirtualPackageTests
{
	private const string ComponentSpecification =
		"disktype=gpt\n\nfile payload.bin\nmkdir extras\nfile extras\\resource.bin\nattribute read-only extras\\resource.bin\n";

	private static void WriteZip(string path, params (string Name, string Content)[] entries)
	{
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

		foreach (var (name, content) in entries)
		{
			var entry = archive.CreateEntry(name);
			using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
			writer.Write(content);
		}
	}

	[Fact]
	public void SpecificationBackingResolvesReferencesRelativeToTheSpecification()
	{
		using var folder = new TempFolder();
		folder.WriteText("package-specification.txt", ComponentSpecification);
		folder.WriteFile("payload.bin", [1, 2, 3]);
		folder.WriteFile("extras/resource.bin", [4, 5]);

		var package = new SpecificationVirtualPackage(Path.Combine(folder.Path, "package-specification.txt"));
		var container = package.ReadContainer();

		Assert.Equal("package-specification.txt", package.SpecificationName);
		Assert.Equal("gpt", container.GetValue("disktype"));
		Assert.NotNull(container.GetFile("payload.bin"));
		Assert.NotNull(container.GetFile("extras\\resource.bin"));
		Assert.NotNull(container.GetFile("package-specification.txt"));
		Assert.Equal(new byte[] { 4, 5 }, Fixtures.ReadAllBytes(container.GetFile("extras\\resource.bin")));
	}

	[Fact]
	public void ZipBackingReadsTheSameSpecificationToTheSameContainer()
	{
		using var folder = new TempFolder();
		var zipPath = Path.Combine(folder.Path, "component.zip");
		WriteZip(zipPath,
			("package-specification.txt", ComponentSpecification),
			("payload.bin", "abc"),
			("extras/resource.bin", "de"));

		using var package = new ZipVirtualPackage(zipPath);
		var container = package.ReadContainer();

		Assert.Equal("package-specification.txt", package.SpecificationName);
		Assert.Equal("gpt", container.GetValue("disktype"));
		Assert.NotNull(container.GetFile("payload.bin"));
		Assert.NotNull(container.GetFile("extras\\resource.bin"));
		Assert.Equal(4, container.Commands.Count());
	}

	[Fact]
	public void ZipRootRuleAcceptsASingleWrappingSubfolder()
	{
		using var folder = new TempFolder();
		var zipPath = Path.Combine(folder.Path, "wrapped.zip");
		WriteZip(zipPath,
			("component/package-specification.txt", ComponentSpecification),
			("component/payload.bin", "abc"),
			("component/extras/resource.bin", "de"));

		using var package = new ZipVirtualPackage(zipPath);
		var container = package.ReadContainer();

		Assert.NotNull(container.GetFile("payload.bin"));
		Assert.NotNull(container.GetFile("extras\\resource.bin"));
	}

	[Fact]
	public void ZipRootRuleRejectsAMalformedPackage()
	{
		using var folder = new TempFolder();
		var zipPath = Path.Combine(folder.Path, "malformed.zip");
		WriteZip(zipPath,
			("one/package-specification.txt", ComponentSpecification),
			("two/payload.bin", "abc"));

		var exception = Assert.Throws<InvalidOperationException>(() => new ZipVirtualPackage(zipPath));

		Assert.Contains("package-specification.txt", exception.Message);

		using var reopened = new FileStream(zipPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

		Assert.True(reopened.CanWrite);
	}

	[Fact]
	public void ZipPackageDoesNotFallBackToLegacyStageSpecificationNames()
	{
		using var folder = new TempFolder();
		var zipPath = Path.Combine(folder.Path, "legacy.zip");
		WriteZip(zipPath, ("kernel-manifest.txt", "kernel=kernel.bin\nplatform=x86\n"), ("kernel.bin", "kernel"));

		var exception = Assert.Throws<InvalidOperationException>(() => new ZipVirtualPackage(zipPath));

		Assert.Contains("package-specification.txt", exception.Message);
	}

	[Fact]
	public void InvalidZipDoesNotLeaveOwnedFileOpen()
	{
		using var folder = new TempFolder();
		var zipPath = folder.WriteText("invalid.zip", "not a zip file");

		Assert.Throws<InvalidDataException>(() => new ZipVirtualPackage(zipPath));

		using var reopened = new FileStream(zipPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

		Assert.True(reopened.CanWrite);
	}

	[Fact]
	public void MalformedPackageDoesNotCloseCallerOwnedStream()
	{
		using var stream = new MemoryStream();
		using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
			archive.CreateEntry("other.txt");

		stream.Position = 0;
		Assert.Throws<InvalidOperationException>(() => new ZipVirtualPackage(stream));
		Assert.True(stream.CanRead);
	}

	[Fact]
	public void AMissingReferencedFileFails()
	{
		using var folder = new TempFolder();
		folder.WriteText("package-specification.txt", "file missing.bin\n");

		var package = new SpecificationVirtualPackage(Path.Combine(folder.Path, "package-specification.txt"));
		var exception = Assert.Throws<InvalidOperationException>(() => package.ReadContainer());
		Assert.Contains("missing.bin", exception.Message);
	}

	[Fact]
	public void ZipPackageWriterRoundTripsThroughTheZipBacking()
	{
		using var folder = new TempFolder();

		var container = new VirtualContainer();
		container.Add("kernel", "mosa.bin");
		container.Add("platform", "x64");
		container.Add(new FileCommand("mosa.bin"));
		container.Add(VirtualFile.FromBytes("mosa.bin", Fixtures.SeededKernel(1024)));
		container.Add(VirtualFile.FromBytes("package-specification.txt", Encoding.UTF8.GetBytes(container.ToManifestText())));

		var zipPath = Path.Combine(folder.Path, "kernel.zip");
		using (var stream = File.Create(zipPath))
			ZipPackageWriter.Write(container, stream);

		using var package = new ZipVirtualPackage(zipPath);
		var read = package.ReadContainer();

		Assert.Equal("package-specification.txt", package.SpecificationName);
		Assert.Equal("mosa.bin", read.GetValue("kernel"));
		Assert.Equal("x64", read.GetValue("platform"));
		Assert.Equal(1024, read.GetFile("mosa.bin").Length);
	}
}
