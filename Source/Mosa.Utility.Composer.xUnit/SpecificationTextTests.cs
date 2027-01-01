// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Composer.xUnit;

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

		var pair = Assert.Single(items.OfType<NameValueItem>());
		Assert.Equal("kernel", pair.Name);
		Assert.Equal("mosa.bin", pair.Value);
	}

	[Fact]
	public void PairSplitsOnTheFirstEqualsSign()
	{
		var items = SpecificationText.Parse("cmdline=kernel.bin -flag=value\n");

		var pair = Assert.Single(items.OfType<NameValueItem>());
		Assert.Equal("cmdline", pair.Name);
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
		Assert.Equal("x86", items.OfType<NameValueItem>().Single(pair => pair.Name == "platform").Value);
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

	[Fact]
	public void TrailingCommentIsCapturedOnAPair()
	{
		var items = SpecificationText.Parse("kernel=mosa.bin # the kernel image\nplatform=x64\n");

		var kernel = Assert.Single(items.OfType<NameValueItem>(), pair => pair.Name == "kernel");
		Assert.Equal("the kernel image", kernel.Comment);
		Assert.Null(Assert.Single(items.OfType<NameValueItem>(), pair => pair.Name == "platform").Comment);
	}

	[Fact]
	public void TrailingCommentIsCapturedOnFileAndMetadataCommands()
	{
		var items = SpecificationText.Parse("file library-boot.obj # additional one time code for boot\nmetadata map.txt # link map\n");

		var file = Assert.IsType<FileCommand>(Assert.Single(items.OfType<CommandItem>(), item => item.Command is FileCommand).Command);
		Assert.Equal("additional one time code for boot", file.Comment);

		var metadata = Assert.IsType<MetadataCommand>(Assert.Single(items.OfType<CommandItem>(), item => item.Command is MetadataCommand).Command);
		Assert.Equal("link map", metadata.Comment);

		// And written back, on the same lines.
		var written = SpecificationText.Write(items);
		Assert.Contains("file library-boot.obj # additional one time code for boot", written);
		Assert.Contains("metadata map.txt # link map", written);
	}

	[Fact]
	public void FileCommandParsesTheBracketedPartition()
	{
		Assert.True(SpecificationText.TryParseCommand("file [0] test.txt", out var command));

		var file = Assert.IsType<FileCommand>(command);
		Assert.Equal(0, file.Partition);
		Assert.Equal("test.txt", file.Source);
		Assert.Null(file.Target);

		Assert.True(SpecificationText.TryParseCommand("file [2] source.bin target.bin", out var targeted));
		var targetedFile = Assert.IsType<FileCommand>(targeted);
		Assert.Equal(2, targetedFile.Partition);
		Assert.Equal("source.bin", targetedFile.Source);
		Assert.Equal("target.bin", targetedFile.Target);

		// Without brackets, there is no explicit partition.
		Assert.True(SpecificationText.TryParseCommand("file plain.txt", out var plain));
		Assert.Null(Assert.IsType<FileCommand>(plain).Partition);

		// The bracketed form is also the written form.
		Assert.Equal("file [0] test.txt", SpecificationText.FormatCommand(file));
	}

	[Fact]
	public void SelectParsesAPartitionNumber()
	{
		Assert.True(SpecificationText.TryParseCommand("select 1", out var command));

		Assert.Equal(1, Assert.IsType<SelectCommand>(command).Partition);
		Assert.Equal("select 1", SpecificationText.FormatCommand(command));
		Assert.Throws<FormatException>(() => SpecificationText.TryParseCommand("select boot", out _));
	}
}
