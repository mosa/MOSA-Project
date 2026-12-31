// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.FileSystem.FAT;
using Mosa.Utility.Pipeline.Image;
using Xunit;

namespace Mosa.Utility.Pipeline.xUnit;

public class LongFileNameTests
{
	private static VirtualContainer ContainerWithKernel(string kernelName, byte[] kernelBytes)
	{
		var container = new VirtualContainer();
		container.Add("kernel", kernelName);
		container.Add("platform", "x64");
		container.Add(VirtualFile.FromBytes(kernelName, kernelBytes));
		return container;
	}

	private static void AddFile(VirtualContainer container, string name, byte[] content, string target = null)
	{
		container.Add(VirtualFile.FromBytes(name, content));
		container.Add(new FileCommand(name, target ?? name));
	}

	private static MemoryStream BuildImage(VirtualContainer container)
	{
		var image = new MemoryStream();
		new ImageBuilder().Build(container, new ImageBuilderOptions(), image);
		return image;
	}

	[Fact]
	public void LongFileNameIsStoredWithItsShortNameAndReadsBack()
	{
		var kernelBytes = Fixtures.SeededKernel(1024);
		var content = Encoding.UTF8.GetBytes("long file name content");
		var container = ContainerWithKernel("kernel-x64.bin", kernelBytes);
		AddFile(container, "component-specification-1.txt", content);

		using var image = BuildImage(container);
		var bytes = image.ToArray();

		// The long name resolves exactly from its VFAT entries; its
		// short name is the converted one the filesystem has always
		// produced, and the file opens through it.
		var root = ImageLongNameScan.Scan(new MemoryStream(bytes));
		var entry = root.Entries.Single(candidate => candidate.LongName == "component-specification-1.txt");
		Assert.Equal("COMPONENTXT", entry.ShortName);
		Assert.False(entry.IsDirectory);
		Assert.Equal((uint)content.Length, entry.Size);

		// The kernel keeps its converted short name too, and gains its
		// exact name as a long name; it still reads back by that name.
		var kernel = root.Entries.Single(candidate => candidate.LongName == "kernel-x64.bin");
		Assert.Equal("KERNEL-XBIN", kernel.ShortName);

		using var readBack = ImageReadBack.Open(new MemoryStream(bytes));
		Assert.Equal(content, readBack.ReadFile("COMPONEN.TXT"));
		Assert.Equal(kernelBytes, readBack.ReadFile("kernel-x64.bin"));
	}

	[Fact]
	public void TwoLongNamesSharingAPrefixGetDistinctShortNames()
	{
		var contentA = new byte[] { 1, 2, 3 };
		var contentB = new byte[] { 4, 5, 6, 7 };
		var container = ContainerWithKernel("kernel.bin", Fixtures.SeededKernel(1024));
		AddFile(container, "LongNameFileA.txt", contentA);
		AddFile(container, "LongNameFileB.txt", contentB);

		using var image = BuildImage(container);
		var bytes = image.ToArray();

		// Both convert to LONGNAME.TXT; the first keeps it, the second
		// gets the ~1 alias. Both land, with their own contents.
		var root = ImageLongNameScan.Scan(new MemoryStream(bytes));
		var first = root.Entries.Single(candidate => candidate.LongName == "LongNameFileA.txt");
		var second = root.Entries.Single(candidate => candidate.LongName == "LongNameFileB.txt");
		Assert.Equal("LONGNAMETXT", first.ShortName);
		Assert.Equal("LONGNA~1TXT", second.ShortName);

		using var readBack = ImageReadBack.Open(new MemoryStream(bytes));
		Assert.Equal(contentA, readBack.ReadFile("LONGNAME.TXT"));
		Assert.Equal(contentB, readBack.ReadFile("LONGNA~1.TXT"));
	}

	[Fact]
	public void LongNamedFolderResolvesByItsLongPath()
	{
		var content = Encoding.UTF8.GetBytes("inner content");
		var container = ContainerWithKernel("kernel.bin", Fixtures.SeededKernel(1024));
		AddFile(container, "INNER.TXT", content, "Long Folder Name\\INNER.TXT");

		using var image = BuildImage(container);
		var bytes = image.ToArray();

		var root = ImageLongNameScan.Scan(new MemoryStream(bytes));
		var folder = root.Entries.Single(candidate => candidate.LongName == "Long Folder Name");
		Assert.True(folder.IsDirectory);
		Assert.Equal("LONG_FOL   ", folder.ShortName);

		var inside = ImageLongNameScan.Scan(new MemoryStream(bytes), "Long Folder Name");
		var file = inside.Entries.Single(candidate => candidate.ShortName == "INNER   TXT");
		Assert.Null(file.LongName);

		using var readBack = ImageReadBack.Open(new MemoryStream(bytes));
		Assert.Equal(content, readBack.ReadFile("LONG_FOL\\INNER.TXT"));
	}

	[Fact]
	public void DirectoryAttributesAreWrittenAndPersistedInTheImageManifest()
	{
		var container = ContainerWithKernel("kernel.bin", Fixtures.SeededKernel(1024));

		AddFile(container, "INNER.TXT", Encoding.UTF8.GetBytes("inner content"), "Long Folder Name\\INNER.TXT");
		container.Add(new MkdirCommand("Empty Folder"));
		container.Add(new AttribCommand("hidden", "Empty Folder"));
		container.Add(new AttribCommand("read-only", "Long Folder Name"));

		using var image = new MemoryStream();
		var result = new ImageBuilder().Build(container, new ImageBuilderOptions(), image);

		var root = ImageLongNameScan.Scan(image);
		var emptyFolder = root.Entries.Single(entry => entry.LongName == "Empty Folder");

		Assert.True(emptyFolder.IsDirectory);
		Assert.True((emptyFolder.Attributes & FatFileAttributes.Hidden) != 0);
		Assert.True((emptyFolder.Attributes & FatFileAttributes.SubDirectory) != 0);

		var longFolder = root.Entries.Single(entry => entry.LongName == "Long Folder Name");

		Assert.True((longFolder.Attributes & FatFileAttributes.ReadOnly) != 0);

		Assert.Contains(new AttribCommand("hidden", "Empty Folder"), result.Commands);
		Assert.Contains(new AttribCommand("read-only", "Long Folder Name"), result.Commands);
		Assert.Contains("attribute hidden \"Empty Folder\"", result.ToManifestText());
		Assert.Contains("attribute read-only \"Long Folder Name\"", result.ToManifestText());
	}

	[Fact]
	public void CleanShortNamesProduceNoLongNameEntries()
	{
		var content = Encoding.UTF8.GetBytes("plain content");
		var container = ContainerWithKernel("kernel.bin", Fixtures.SeededKernel(1024));
		AddFile(container, "PLAIN.TXT", content);

		using var image = BuildImage(container);
		var bytes = image.ToArray();

		var root = ImageLongNameScan.Scan(new MemoryStream(bytes));
		Assert.Equal(0, root.LongNameEntryCount);

		var file = root.Entries.Single(candidate => candidate.ShortName == "PLAIN   TXT");
		Assert.Null(file.LongName);

		var kernel = root.Entries.Single(candidate => candidate.ShortName == "KERNEL  BIN");
		Assert.Null(kernel.LongName);

		using var readBack = ImageReadBack.Open(new MemoryStream(bytes));
		Assert.Equal(content, readBack.ReadFile("PLAIN.TXT"));
	}
}
