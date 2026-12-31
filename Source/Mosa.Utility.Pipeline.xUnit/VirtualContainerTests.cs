// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Pipeline.xUnit;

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

		Assert.Equal(["second", "first"], container.KeyValues.Select(pair => pair.Key).ToArray());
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
		Assert.Equal(["disktype", "platform"], container.KeyValues.Select(pair => pair.Key).ToArray());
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

		Assert.Equal(["platform", "kernel"], target.KeyValues.Select(pair => pair.Key).ToArray());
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
}
