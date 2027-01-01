// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public class VirtualContainerTests
{
	[Fact]
	public void EachSetKeepsItsOwnOrder()
	{
		var container = new VirtualContainer();
		container.Add("second", "2");
		container.Add("first", "1");
		container.Add(new MkdirCommand("extras"));
		container.Add(new FileCommand("a.bin"));
		container.Add(VirtualFile.FromBytes("a.bin", [1]));
		container.Add(VirtualFile.FromBytes("b.bin", [2]));

		Assert.Equal(["second", "first"], container.NameValues.Select(pair => pair.Name).ToArray());
		Assert.Equal(["extras", "a.bin"], container.Commands.Select(command => command switch
		{
			MkdirCommand mkdir => mkdir.Path,
			FileCommand file => file.Source,
			_ => "?"
		}).ToArray());
		Assert.Equal(["a.bin", "b.bin"], container.Files.Select(file => file.Name).ToArray());
	}

	[Fact]
	public void GetValueIsCaseInsensitive()
	{
		var container = new VirtualContainer();
		container.Add("Kernel", "mosa.bin");

		Assert.Equal("mosa.bin", container.GetValue("kernel"));
		Assert.Equal("mosa.bin", container.GetValue("KERNEL"));
		Assert.Null(container.GetValue("platform"));
	}

	[Fact]
	public void LaterPairReplacesEarlierInPlace()
	{
		var container = new VirtualContainer();
		container.Add("disktype", "mbr");
		container.Add("platform", "x86");
		container.Add("disktype", "gpt");

		Assert.Equal("gpt", container.GetValue("disktype"));
		Assert.Equal(["disktype", "platform"], container.NameValues.Select(pair => pair.Name).ToArray());
	}

	[Fact]
	public void CopyFromAddsSetBySet()
	{
		var source = new VirtualContainer();
		source.Add("kernel", "mosa.bin");
		source.Add(new FileCommand("mosa.bin"));
		source.Add(VirtualFile.FromBytes("mosa.bin", [7]));

		var target = new VirtualContainer();
		target.Add("platform", "x64");
		target.CopyFrom(source);

		Assert.Equal(["platform", "kernel"], target.NameValues.Select(pair => pair.Name).ToArray());
		Assert.Single(target.Commands);
		Assert.Single(target.Files);
	}

	[Fact]
	public void ManifestTextWritesPairsFirstThenCommandsWithBlankLineBetween()
	{
		var container = new VirtualContainer();
		container.Add(new FileCommand("mosa.bin"));
		container.Add("kernel", "mosa.bin");
		container.Add("platform", "x86");
		container.Add(new MkdirCommand("extras"));

		var text = container.ToManifestText();

		Assert.Equal(
			"kernel=mosa.bin\nplatform=x86\n\nfile mosa.bin\nmkdir extras\n",
			text);
	}

	[Fact]
	public void ManifestTextRoundTrips()
	{
		var container = new VirtualContainer();
		container.Add("kernel", "mosa.bin");
		container.Add("platform", "x86");
		container.Add(new FileCommand("library-boot.obj"));
		container.Add(new AttribCommand("read-only", "extras\\resource.bin"));
		container.Add(new FileCommand("extras\\resource.bin"));

		var roundTripped = VirtualContainer.FromManifestText(container.ToManifestText());

		Assert.Equal(container.ToManifestText(), roundTripped.ToManifestText());
		Assert.Equal("mosa.bin", roundTripped.GetValue("kernel"));
		Assert.Equal(3, roundTripped.Commands.Count());
	}

	[Fact]
	public void CommentsRoundTripOnPairsCommandsAndFiles()
	{
		var container = VirtualContainer.FromManifestText(
			"kernel=mosa.bin # the kernel\n" +
			"platform=x64\n" +
			"\n" +
			"file library-boot.obj # additional one time code for boot\n" +
			"metadata map.txt # link map\n");

		var kernel = Assert.Single(container.NameValues, pair => pair.Name == "kernel");
		Assert.Equal("the kernel", kernel.Comment);
		Assert.Equal("additional one time code for boot", Assert.IsType<FileCommand>(container.Commands.First()).Comment);
		Assert.Equal("link map", Assert.IsType<MetadataCommand>(container.Commands.Last()).Comment);

		// Serializing and re-parsing keeps every comment on its item.
		var roundTripped = VirtualContainer.FromManifestText(container.ToManifestText());
		Assert.Equal(container.ToManifestText(), roundTripped.ToManifestText());
		Assert.Equal("the kernel", Assert.Single(roundTripped.NameValues, pair => pair.Name == "kernel").Comment);

		// A file carries its comment as well.
		var file = VirtualFile.FromBytes("map.txt", [1], comment: "link map");
		Assert.Equal("link map", file.Comment);
		Assert.Equal("link map", file.AsMetadata().Comment);
	}

	[Fact]
	public void CreateManifestPutsTheSerializedContainerInAsMetadata()
	{
		var container = new VirtualContainer();
		container.Add("kernel", "mosa.bin");
		container.Add("platform", "x64");
		container.Add(new FileCommand("mosa.bin"));
		container.Add(VirtualFile.FromBytes("mosa.bin", [1]));

		var manifest = container.CreateManifest("package-specification.txt");

		Assert.True(manifest.IsMetadata);
		Assert.Same(manifest, container.GetFile("package-specification.txt"));
		Assert.Equal(container.ToManifestText(), Fixtures.ReadAllText(manifest));
	}

	[Fact]
	public void CreateManifestReplacesAnEarlierManifestOfTheSameName()
	{
		var container = new VirtualContainer();
		container.Add("kernel", "mosa.bin");

		var first = container.CreateManifest("package-specification.txt");
		container.Add("platform", "x64");
		var second = container.CreateManifest("package-specification.txt");

		Assert.NotSame(first, second);
		Assert.Same(second, container.GetFile("package-specification.txt"));
		Assert.Single(container.Files, file => file.Name == "package-specification.txt");
		Assert.Contains("platform=x64", Fixtures.ReadAllText(second));
	}

	[Fact]
	public void AddFirstPutsAPairAtTheFrontReplacingAnyEarlierOne()
	{
		var container = new VirtualContainer();
		container.Add("kernel", "mosa.bin");
		container.Add("image", "old.img");
		container.Add("platform", "x64");

		container.AddFirst("image", "new.img");

		Assert.Equal(["image", "kernel", "platform"], container.NameValues.Select(pair => pair.Name).ToArray());
		Assert.Equal("new.img", container.GetValue("image"));
	}
}
