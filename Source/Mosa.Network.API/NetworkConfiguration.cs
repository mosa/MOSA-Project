// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Network.API;

public enum NetworkConfigurationSource : byte
{
	None,
	Static,
	Dhcp
}

/// <summary>Address configuration snapshot; a default value represents an unconfigured interface.</summary>
public readonly struct NetworkConfiguration
{
	public NetworkAddress Address { get; }
	public NetworkAddress SubnetMask { get; }
	public NetworkAddress Gateway { get; }
	public NetworkAddress DnsServer { get; }
	public NetworkConfigurationSource Source { get; }
	public bool IsConfigured => Source != NetworkConfigurationSource.None;

	public NetworkConfiguration(NetworkAddress address, NetworkAddress subnetMask, NetworkAddress gateway, NetworkAddress dnsServer, NetworkConfigurationSource source)
	{
		if (address.IsUnspecified || subnetMask.Family != address.Family
			|| (!gateway.IsUnspecified && gateway.Family != address.Family)
			|| (!dnsServer.IsUnspecified && dnsServer.Family != address.Family))
			throw new ArgumentException("Configuration address families must match");
		if (source != NetworkConfigurationSource.Static && source != NetworkConfigurationSource.Dhcp)
			throw new ArgumentOutOfRangeException(nameof(source));
		Address = address;
		SubnetMask = subnetMask;
		Gateway = gateway;
		DnsServer = dnsServer;
		Source = source;
	}

	/// <summary>Parses static IPv4 settings. Gateway and DNS may be omitted.</summary>
	public static bool TryParseStaticIPv4(string addressText, string maskText, string gatewayText, string dnsText, out NetworkConfiguration configuration)
	{
		configuration = default;
		if (!NetworkAddress.TryParseIPv4(addressText, out var address) || !address.TryGetIPv4(out var ip)
			|| !IsUnicastIPv4(ip) || !NetworkAddress.TryParseIPv4(maskText, out var mask) || !mask.TryGetIPv4(out var maskValue))
			return false;
		var inverse = ~maskValue;
		if ((inverse & unchecked(inverse + 1)) != 0)
			return false;
		var gateway = default(NetworkAddress);
		if (!string.IsNullOrEmpty(gatewayText)
			&& (!NetworkAddress.TryParseIPv4(gatewayText, out gateway) || !gateway.TryGetIPv4(out var gatewayValue) || !IsUnicastIPv4(gatewayValue)))
			return false;
		var dns = default(NetworkAddress);
		if (!string.IsNullOrEmpty(dnsText)
			&& (!NetworkAddress.TryParseIPv4(dnsText, out dns) || !dns.TryGetIPv4(out var dnsValue) || !IsUnicastIPv4(dnsValue)))
			return false;
		configuration = new NetworkConfiguration(address, mask, gateway, dns, NetworkConfigurationSource.Static);
		return true;
	}

	private static bool IsUnicastIPv4(uint value)
		=> value != 0 && value != 0xFFFFFFFF && (value & 0xF0000000) != 0xE0000000;
}
