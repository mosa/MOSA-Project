// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Mosa.Utility.Composer.Compiler;
using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public sealed class KernelElfNotesTests
{
	private static readonly byte[] BuildId = Enumerable.Range(0, 20).Select(value => (byte)value).ToArray();
	private static readonly string BuildIdText = Convert.ToHexStringLower(BuildId);

	[Theory]
	[InlineData("Core2", "base", false)]
	[InlineData("SandyBridge", "sandybridge", true)]
	[InlineData("Haswell", "modern", false)]
	public void LooseKernelNotesDetermineMetadata(string name, string generation, bool elf32)
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel.bin", Elf(name, 1, BuildId, elf32));
		var container = new VirtualContainer();
		var handler = new KernelFileHandler(path);

		handler.Apply(container);

		Assert.Equal(generation, container.GetValue("generation"));
		Assert.Equal(BuildIdText, container.GetValue("buildid"));
		Assert.Empty(handler.Warnings);
	}

	[Theory]
	[InlineData(null, 1u)]
	[InlineData("FutureCpu", 1u)]
	[InlineData("Haswell", 2u)]
	public void MissingUnknownOrFutureGenerationIsNotReported(string generation, uint version)
	{
		using var folder = new TempFolder();
		var path = folder.WriteFile("kernel.bin", Elf(generation, version, null));
		var container = new VirtualContainer();
		var handler = new KernelFileHandler(path);

		handler.Apply(container);

		Assert.Null(container.GetValue("generation"));
		Assert.Null(container.GetValue("buildid"));
		Assert.Empty(handler.Warnings);
	}

	[Theory]
	[InlineData("Haswell", true, "generation=base\nbuildid=deadbeef\n", "modern", true)]
	[InlineData("Haswell", true, "generation=modern\nbuildid=000102030405060708090a0b0c0d0e0f10111213\n", "modern", false)]
	[InlineData("Haswell", false, "generation=modern\nbuildid=deadbeef\n", "modern", false)]
	[InlineData(null, true, "generation=base\nbuildid=000102030405060708090a0b0c0d0e0f10111213\n", "base", false)]
	[InlineData(null, false, "generation=base\nbuildid=deadbeef\n", "base", false)]
	[InlineData(null, false, "", null, false)]
	public void PackageReadsKernelNotesAndUsesSpecificationOnlyAsFallback(string generation, bool includeId, string pairs, string expected, bool warning)
	{
		using var folder = new TempFolder();
		var input = Path.Combine(folder.Path, "input.zip");
		var output = Path.Combine(folder.Path, "output.zip");

		using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
		{
			using (var writer = new StreamWriter(zip.CreateEntry("package-specification.txt").Open()))
				writer.Write("kernel=nested/kernel.bin\nplatform=x64\n" + pairs);

			using var kernel = zip.CreateEntry("nested/kernel.bin").Open();
			kernel.Write(Elf(generation, 1, includeId ? BuildId : null));
		}

		var result = new ComposerRunner().Run(new ComposerRunOptions { Kernel = input, Output = output });

		Assert.True(result.Success, result.Error?.ToString());
		Assert.Equal(warning ? 2 : 0, result.Warnings.Count);
		using var archive = ZipFile.OpenRead(output);
		using var reader = new StreamReader(archive.GetEntry("package-specification.txt").Open());
		var manifest = VirtualContainer.FromManifestText(reader.ReadToEnd());
		Assert.Equal(expected, manifest.GetValue("generation"));
		Assert.Equal(includeId ? BuildIdText : pairs.Contains("buildid=") ? "deadbeef" : null, manifest.GetValue("buildid"));
	}

	[Theory]
	[InlineData("Haswell", 2u)]
	[InlineData("Unknown", 1u)]
	public void UnreadableMosaNoteDoesNotFallBackToSpecification(string generation, uint version)
	{
		using var folder = new TempFolder();
		folder.WriteFile("kernel.bin", Elf(generation, version, null));
		var input = folder.WriteText("kernel.txt", "kernel=kernel.bin\nplatform=x64\ngeneration=base\n");
		var output = Path.Combine(folder.Path, "output.zip");
		var result = new ComposerRunner().Run(new ComposerRunOptions { Kernel = input, Output = output });

		Assert.True(result.Success, result.Error?.ToString());
		Assert.Empty(result.Warnings);
		using var archive = ZipFile.OpenRead(output);
		using var reader = new StreamReader(archive.GetEntry("package-specification.txt").Open());
		Assert.Null(VirtualContainer.FromManifestText(reader.ReadToEnd()).GetValue("generation"));
	}

	[Fact]
	public void KernelMetadataSurvivesComponentsAndImageSpecification()
	{
		using var folder = new TempFolder();
		var input = folder.WriteFile("kernel.bin", Elf("SandyBridge", 1, BuildId));
		var component = folder.WriteText("component.txt", "generation=modern\nbuildid=wrong\n");
		var specification = folder.WriteText("layout.txt", "generation=base\nbuildid=wrong\npartition-name-0=boot\npartition-filesystem-0=fat32\nselect 0\nfile *\n");
		var output = Path.Combine(folder.Path, "output.zip");
		var options = new ComposerRunOptions { Kernel = input, Output = output, Image = "image.img", Specification = specification };
		options.Components.Add(component);

		var result = new ComposerRunner().Run(options);

		Assert.True(result.Success, result.Error?.ToString());
		using var archive = ZipFile.OpenRead(output);
		using var reader = new StreamReader(archive.GetEntry("package-specification.txt").Open());
		var manifest = VirtualContainer.FromManifestText(reader.ReadToEnd());
		Assert.Equal("sandybridge", manifest.GetValue("generation"));
		Assert.Equal(BuildIdText, manifest.GetValue("buildid"));
	}

	private static byte[] Elf(string generation, uint version, byte[] buildId, bool elf32 = false)
	{
		using var notes = new MemoryStream();
		using (var writer = new BinaryWriter(notes, Encoding.ASCII, leaveOpen: true))
		{
			if (generation != null)
			{
				Note(writer, "MOSA", 0, BitConverter.GetBytes(version));
				Note(writer, "MOSA", 99, [1, 2, 3]);
				Note(writer, "MOSA", 1, Encoding.ASCII.GetBytes(generation));
			}

			if (buildId != null)
				Note(writer, "GNU", 3, buildId);
		}

		var sectionOffset = elf32 ? 52 : 64;
		var entrySize = elf32 ? 40 : 64;
		var noteOffset = sectionOffset + entrySize;
		var bytes = new byte[noteOffset + notes.Length];
		using var stream = new MemoryStream(bytes);
		using var output = new BinaryWriter(stream);
		output.Write(new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F', elf32 ? (byte)1 : (byte)2, 1, 1 });
		stream.Position = 18;
		output.Write((ushort)(elf32 ? 3 : 62));
		stream.Position = elf32 ? 32 : 40;

		if (elf32)
			output.Write((uint)sectionOffset);
		else
			output.Write((ulong)sectionOffset);

		stream.Position = elf32 ? 46 : 58;
		output.Write((ushort)entrySize);
		output.Write((ushort)1);
		stream.Position = sectionOffset + 4;
		output.Write(7u);
		stream.Position = sectionOffset + (elf32 ? 16 : 24);

		if (elf32)
		{
			output.Write((uint)noteOffset);
			output.Write((uint)notes.Length);
		}
		else
		{
			output.Write((ulong)noteOffset);
			output.Write((ulong)notes.Length);
		}

		stream.Position = noteOffset;
		output.Write(notes.ToArray());
		return bytes;
	}

	private static void Note(BinaryWriter writer, string owner, uint type, byte[] data)
	{
		var name = Encoding.ASCII.GetBytes(owner + "\0");
		writer.Write((uint)name.Length);
		writer.Write((uint)data.Length);
		writer.Write(type);
		writer.Write(name);
		for (var index = name.Length; index % 4 != 0; index++) writer.Write((byte)0);
		writer.Write(data);
		for (var index = data.Length; index % 4 != 0; index++) writer.Write((byte)0);
	}
}
