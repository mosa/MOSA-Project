// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Lab;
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
