// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network.API;

public enum NetworkAddressFamily : byte
{
	Unspecified,
	IPv4
}

/// <summary>An opaque network address. Protocol-specific conversion is performed at the IP boundary.</summary>
public readonly struct NetworkAddress
{
	private readonly uint value;

	public NetworkAddressFamily Family { get; }
	public bool IsUnspecified => Family == NetworkAddressFamily.Unspecified;

	private NetworkAddress(uint value)
	{
		this.value = value;
		Family = NetworkAddressFamily.IPv4;
	}

	public static NetworkAddress IPv4(byte a, byte b, byte c, byte d)
		=> new NetworkAddress(((uint)a << 24) | ((uint)b << 16) | ((uint)c << 8) | d);

	/// <summary>Creates an IPv4 address from a network-byte-order integer at the IP boundary.</summary>
	public static NetworkAddress FromIPv4NetworkOrder(uint address) => new NetworkAddress(address);

	/// <summary>Returns the IPv4 address as a network-byte-order integer.</summary>
	public bool TryGetIPv4(out uint address)
	{
		address = value;
		return Family == NetworkAddressFamily.IPv4;
	}

	public static bool TryParseIPv4(string text, out NetworkAddress address)
	{
		address = default;
		if (string.IsNullOrEmpty(text))
			return false;
		uint result = 0;
		uint octet = 0;
		var digits = 0;
		var parts = 0;
		for (var i = 0; i <= text.Length; i++)
		{
			if (i == text.Length || text[i] == '.')
			{
				if (digits == 0 || parts == 4)
					return false;
				result = (result << 8) | octet;
				parts++;
				octet = 0;
				digits = 0;
				continue;
			}
			var character = text[i];
			if (character < '0' || character > '9' || digits == 3)
				return false;
			octet = octet * 10 + (uint)(character - '0');
			if (octet > 255)
				return false;
			digits++;
		}
		if (parts != 4)
			return false;
		address = new NetworkAddress(result);
		return true;
	}

	public override bool Equals(object obj) => obj is NetworkAddress other && this == other;
	public override int GetHashCode() => (int)value ^ (int)Family;
	public static bool operator ==(NetworkAddress left, NetworkAddress right) => left.Family == right.Family && left.value == right.value;
	public static bool operator !=(NetworkAddress left, NetworkAddress right) => !(left == right);
}
