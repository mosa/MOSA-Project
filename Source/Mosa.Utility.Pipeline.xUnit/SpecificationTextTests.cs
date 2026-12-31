// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Pipeline.xUnit;

public class SpecificationTextTests
{
	[Fact]
	public void CommentStartsOnlyAtATokenBoundary()
	{
		var items = SpecificationText.Parse("file a#b.txt # the comment\nfile other.bin\n");

		var commands = items.OfType<CommandItem>().Select(item => (FileCommand)item.Command).ToArray();
		Assert.Equal(2, commands.Length);
		Assert.Equal("a#b.txt", commands[0].Source);
		Assert.Equal("other.bin", commands[1].Source);
	}

	[Fact]
	public void FullLineCommentsAndBlankLinesAreIgnored()
	{
		var items = SpecificationText.Parse("# a comment\n\n   \n#another\nkernel=mosa.bin\n");

		var pair = Assert.Single(items.OfType<KeyValueItem>());
		Assert.Equal("kernel", pair.Key);
		Assert.Equal("mosa.bin", pair.Value);
	}

	[Fact]
	public void PairSplitsOnTheFirstEqualsSign()
	{
		var items = SpecificationText.Parse("cmdline=kernel.bin -flag=value\n");

		var pair = Assert.Single(items.OfType<KeyValueItem>());
		Assert.Equal("cmdline", pair.Key);
		Assert.Equal("kernel.bin -flag=value", pair.Value);
	}

	[Fact]
	public void AttribIsTheShortFormOfAttribute()
	{
		Assert.True(SpecificationText.TryParseCommand("attrib read-only extras\\resource.bin", out var command));

		var attrib = Assert.IsType<AttribCommand>(command);
		Assert.Equal("read-only", attrib.Attribute);
		Assert.Equal("extras\\resource.bin", attrib.Path);
	}

	[Fact]
	public void CrLfAndLfAreBothAccepted()
	{
		var items = SpecificationText.Parse("kernel=mosa.bin\r\nplatform=x86\nfile mosa.bin\r\n");

		Assert.Equal(3, items.Count);
		Assert.Equal("x86", items.OfType<KeyValueItem>().Single(pair => pair.Key == "platform").Value);
	}

	[Fact]
	public void QuotedParameterMayContainSpaces()
	{
		Assert.True(SpecificationText.TryParseCommand("file \"my file.bin\" target.bin", out var command));

		var file = Assert.IsType<FileCommand>(command);
		Assert.Equal("my file.bin", file.Source);
		Assert.Equal("target.bin", file.Target);
	}

	[Fact]
	public void GarbageLineFails()
	{
		Assert.Throws<FormatException>(() => SpecificationText.Parse("this is not valid\n"));
	}
}
