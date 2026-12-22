// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Network.API;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class NetworkApiTests
{
	[Theory]
	[InlineData("0.0.0.0", 0u)]
	[InlineData("10.0.2.15", 0x0A00020Fu)]
	[InlineData("255.255.255.255", 0xFFFFFFFFu)]
	public void ParsesIpv4InNetworkByteOrder(string text, uint expected)
	{
		Assert.True(NetworkAddress.TryParseIPv4(text, out var address));
		Assert.Equal(NetworkAddressFamily.IPv4, address.Family);
		Assert.True(address.TryGetIPv4(out var actual));
		Assert.Equal(expected, actual);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("10.0.2")]
	[InlineData("10.0.2.15.1")]
	[InlineData("10.0.2.")]
	[InlineData(".10.0.2")]
	[InlineData("10..2.15")]
	[InlineData("10.0.2.256")]
	[InlineData("10.0.2.0000")]
	[InlineData("10.0.2.-1")]
	[InlineData(" 10.0.2.15")]
	public void RejectsMalformedAddresses(string text)
	{
		Assert.False(NetworkAddress.TryParseIPv4(text, out var address));
		Assert.True(address.IsUnspecified);
		Assert.False(address.TryGetIPv4(out _));
	}

	[Fact]
	public void ConfigurationKeepsAddressesAndSourceWithoutExposingWireRepresentation()
	{
		var address = NetworkAddress.IPv4(10, 0, 2, 15);
		var mask = NetworkAddress.IPv4(255, 255, 255, 0);
		var gateway = NetworkAddress.IPv4(10, 0, 2, 2);
		var dns = NetworkAddress.IPv4(10, 0, 2, 3);
		var configuration = new NetworkConfiguration(address, mask, gateway, dns, NetworkConfigurationSource.Dhcp);
		Assert.True(configuration.IsConfigured);
		Assert.Equal(NetworkConfigurationSource.Dhcp, configuration.Source);
		Assert.Equal(address, configuration.Address);
		Assert.Equal(mask, configuration.SubnetMask);
		Assert.Equal(gateway, configuration.Gateway);
		Assert.Equal(dns, configuration.DnsServer);
		Assert.False(default(NetworkConfiguration).IsConfigured);
		Assert.NotEqual(default, NetworkAddress.IPv4(0, 0, 0, 0));
		Assert.Throws<System.ArgumentException>(() => new NetworkConfiguration(address, default, gateway, dns, NetworkConfigurationSource.Static));
		Assert.Throws<System.ArgumentOutOfRangeException>(() => new NetworkConfiguration(address, mask, gateway, dns, NetworkConfigurationSource.None));
	}

	[Fact]
	public void ParsesStaticConfigurationWithOptionalGatewayAndDns()
	{
		Assert.True(NetworkConfiguration.TryParseStaticIPv4("10.0.2.15", "255.255.255.0", "10.0.2.2", "10.0.2.3", out var configuration));
		Assert.Equal(NetworkConfigurationSource.Static, configuration.Source);
		Assert.Equal(NetworkAddress.IPv4(10, 0, 2, 15), configuration.Address);
		Assert.Equal(NetworkAddress.IPv4(10, 0, 2, 2), configuration.Gateway);
		Assert.True(NetworkConfiguration.TryParseStaticIPv4("10.0.2.15", "255.255.255.0", null, null, out configuration));
		Assert.True(configuration.Gateway.IsUnspecified);
		Assert.True(configuration.DnsServer.IsUnspecified);
	}

	[Theory]
	[InlineData("0.0.0.0", "255.255.255.0", null, null)]
	[InlineData("224.0.0.1", "255.255.255.0", null, null)]
	[InlineData("10.0.2.15", "255.0.255.0", null, null)]
	[InlineData("10.0.2.15", "255.255.255.0", "255.255.255.255", null)]
	[InlineData("10.0.2.15", "255.255.255.0", null, "invalid")]
	public void RejectsInvalidStaticConfiguration(string address, string mask, string gateway, string dns)
	{
		Assert.False(NetworkConfiguration.TryParseStaticIPv4(address, mask, gateway, dns, out var configuration));
		Assert.False(configuration.IsConfigured);
	}
}
