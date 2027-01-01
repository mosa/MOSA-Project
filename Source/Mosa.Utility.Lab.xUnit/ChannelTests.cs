// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ChannelTests
{
	[Fact]
	public void SplitsPlainWords()
	{
		var tokens = Channel.Split("list devices");
		Assert.Equal(new[] { "list", "devices" }, tokens);
	}

	[Fact]
	public void QuotedValuesSurviveSplit()
	{
		var tokens = Channel.Split("config power-device=\"MOSA Device Power Switch\"");
		Assert.Equal(new[] { "config", "power-device=MOSA Device Power Switch" }, tokens);
	}

	[Fact]
	public void QuoteRoundTrips()
	{
		foreach (var value in new[] { "plain", "two words", "say \"hi\"", "back\\slash", "" })
		{
			var tokens = Channel.Split("x k=" + Channel.Quote(value));
			Assert.Equal("k=" + value, tokens[1]);
		}
	}

	[Theory]
	[InlineData("clock # ignored \"unterminated", "clock")]
	[InlineData("select none\t# ignored", "select", "none")]
	[InlineData("config name=plain\u2003# ignored", "config", "name=plain")]
	[InlineData("# comment only")]
	[InlineData(" \t# comment only")]
	[InlineData("config name=\"Bench #790\" # ignored", "config", "name=Bench #790")]
	[InlineData("config name=\"Bench \\\"#790\\\"\" # ignored", "config", "name=Bench \"#790\"")]
	[InlineData("file image=mosa#2.bin # ignored", "file", "image=mosa#2.bin")]
	[InlineData("config name=#790", "config", "name=#790")]
	public void CommandCommentsRespectQuotesAndWhitespace(string line, params string[] expected)
	{
		Assert.Equal(expected, Channel.SplitCommand(line));
	}

	[Theory]
	[InlineData("send")]
	[InlineData("boot-options")]
	[InlineData("qmp")]
	public void VerbatimCommandTailsPreserveHashesQuotesAndSpacing(string command)
	{
		const string Tail = "value=\"Bench #790\"  # literal device=other  ";

		Assert.Equal(new[] { command, Tail }, Channel.SplitCommand(command + " " + Tail));
		Assert.Equal(new[] { command, "device=Bench #790", Tail }, Channel.SplitCommand(command + " device=\"Bench #790\" " + Tail));
		Assert.Equal(new[] { command, "# literal" }, Channel.SplitCommand(command + " # literal"));
		Assert.Equal(new[] { command, "device=bench", "# literal" }, Channel.SplitCommand(command + " device=bench # literal"));
		Assert.Equal(new[] { command, "unmatched\" # literal" }, Channel.SplitCommand(command + " unmatched\" # literal"));
	}

	[Fact]
	public void GeneralWireTokensDoNotStripComments()
	{
		Assert.Equal(new[] { "---", "data", "name=#790", "#", "literal" }, Channel.Split("--- data name=#790 # literal"));
	}

	[Fact]
	public void PairsAndBareWords()
	{
		var pairs = new Dictionary<string, string>();
		var bare = new List<string>();

		Channel.ParsePairs(new[] { "register", "device", "name=qemu-1", "mac=52-54-00-aa-00-01" }, 1, pairs, bare);

		Assert.Equal(new[] { "device" }, bare);
		Assert.Equal("qemu-1", pairs["name"]);
	}
}
