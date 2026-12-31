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
	public void PowerSharedIsWrittenOnlyWhenDeclaredOrTrue()
	{
		Assert.True(DeviceConfig.TryParse("mac=18-03-73-4b-8e-1f\n", out var omitted, out _));
		Assert.DoesNotContain("power-shared=", omitted.ToText());
		Assert.True(DeviceConfig.TryParse(Optiplex790, out var declared, out _));
		Assert.Contains("power-shared=false", declared.ToText());
		Assert.Contains("power-shared=true", (omitted with { PowerShared = true }).ToText());
	}

	[Fact]
	public void SeparateWebhookEndpointsRoundTrip()
	{
		const string text = "mac=18-03-73-4b-8e-1f\npower-webhook-on=https://example.test/on\npower-webhook-off=https://example.test/off\n";
		Assert.True(DeviceConfig.TryParse(text, out var config, out var error));
		Assert.Null(error);
		Assert.Equal("https://example.test/on", config.PowerWebhookOn);
		Assert.Equal("https://example.test/off", config.PowerWebhookOff);
		Assert.True(DeviceConfig.TryParse(config.ToText(), out var roundTrip, out error));
		Assert.Null(error);
		Assert.Equal(config.PowerWebhookOn, roundTrip.PowerWebhookOn);
		Assert.Equal(config.PowerWebhookOff, roundTrip.PowerWebhookOff);
	}

	[Fact]
	public void PerKindPowerSettingsRoundTrip()
	{
		const string text = "mac=18-03-73-4b-8e-1f\npower-address=127.0.0.1:8000\npower-token-on=one\npower-token-off=two\npower-relay=2\n";
		Assert.True(DeviceConfig.TryParse(text, out var config, out var error));
		Assert.Null(error);
		Assert.True(DeviceConfig.TryParse(config.ToText(), out var parsed, out error));
		Assert.Null(error);
		Assert.Equal("127.0.0.1:8000", parsed.PowerAddress);
		Assert.Equal("one", parsed.PowerTokenOn);
		Assert.Equal("two", parsed.PowerTokenOff);
		Assert.Equal(2, parsed.PowerRelay);
		Assert.False(DeviceConfig.TryParse("mac=18-03-73-4b-8e-1f\npower-relay=-1\n", out _, out _));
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
