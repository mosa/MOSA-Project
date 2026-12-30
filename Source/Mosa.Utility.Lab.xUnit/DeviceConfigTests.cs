// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class DeviceConfigTests
{
	private const string Optiplex790 = """
		name=optiplex-790
		mac=18-03-73-4B-8E-1F
		kind=physical
		arch=x64
		generation=sandybridge
		enabled=true
		power=wol+plug
		power-device=MOSA Device Power Switch
		power-shared=false
		wol=true
		serial=com3
		serial-kind=rs232
		""";

	[Fact]
	public void ParsesCanonicalDevice()
	{
		Assert.True(DeviceConfig.TryParse(Optiplex790, out var config, out var error));
		Assert.Null(error);
		Assert.Equal("optiplex-790", config.Name);
		Assert.Equal("18-03-73-4b-8e-1f", config.Mac);
		Assert.Equal("physical", config.Kind);
		Assert.True(config.Enabled);
		Assert.True(config.Wol);
		Assert.False(config.PowerShared);
		Assert.Equal("com3", config.Serial);
	}

	[Fact]
	public void RoundTripsThroughText()
	{
		Assert.True(DeviceConfig.TryParse(Optiplex790, out var config, out _));
		Assert.True(DeviceConfig.TryParse(config.ToText(), out var again, out _));
		// Records compare their Extra dictionaries by identity,
		// so equality is field-wise: the emitted text and the
		// extras are what round-tripping promises.
		Assert.Equal(config.ToText(), again.ToText());
		Assert.Equal(config.Extra, again.Extra);
	}

	[Fact]
	public void MissingMacIsAnError()
	{
		Assert.False(DeviceConfig.TryParse("name=no-mac\n", out _, out var error));
		Assert.Contains("mac", error);
	}

	[Fact]
	public void MalformedLineNamesTheLine()
	{
		Assert.False(DeviceConfig.TryParse("mac=18-03-73-4b-8e-1f\nnot-a-pair\n", out _, out var error));
		Assert.Contains("line 2", error);
	}

	[Fact]
	public void UnknownKeysArePreserved()
	{
		Assert.True(DeviceConfig.TryParse("mac=18-03-73-4b-8e-1f\nbench-note=left shelf\n", out var config, out _));
		Assert.Equal("left shelf", config.Extra["bench-note"]);
		Assert.Contains("bench-note=left shelf", config.ToText());
	}
}
