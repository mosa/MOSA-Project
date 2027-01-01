// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

/// <summary>A 48-bit Ethernet address in network byte order.</summary>
public readonly struct MacAddress
{
	public const ulong Mask = 0xFFFFFFFFFFFFul;
	private readonly ushort high;
	private readonly uint low;
	public static MacAddress Broadcast => new MacAddress(0xFFFF, 0xFFFFFFFF);
	public ulong Value => ((ulong)high << 32) | low;
	public bool IsBroadcast => high == 0xFFFF && low == 0xFFFFFFFF;
	public bool IsMulticast => (high & 0x0100) != 0;
	public bool IsZero => high == 0 && low == 0;

	public MacAddress(ulong value) : this((ushort)(value >> 32), (uint)value) { }

	private MacAddress(ushort high, uint low)
	{
		this.high = high;
		this.low = low;
	}

	public bool Matches(MacAddress other) => high == other.high && low == other.low;

	public static bool TryRead(byte[] buffer, int offset, out MacAddress address)
	{
		address = default;
		if (buffer == null || offset < 0 || offset > buffer.Length - 6)
			return false;

		address = new MacAddress(NetworkByteOrder.Read16(buffer, offset), NetworkByteOrder.Read32(buffer, offset + 2));
		return true;
	}

	internal void Write(byte[] buffer, int offset)
	{
		NetworkByteOrder.Write16(buffer, offset, high);
		NetworkByteOrder.Write32(buffer, offset + 2, low);
	}
}

public readonly struct EthernetHeader
{
	public MacAddress Destination { get; }
	public MacAddress Source { get; }
	public ushort EtherType { get; }

	public EthernetHeader(MacAddress destination, MacAddress source, ushort etherType)
	{
		Destination = destination;
		Source = source;
		EtherType = etherType;
	}
}

/// <summary>Ethernet II framing, excluding the NIC-generated FCS.</summary>
public static class Ethernet
{
	public const int HeaderSize = 14;
	public const int MinimumFrameSize = 60;
	public const int MaximumFrameSize = 1514;
	public const ushort IPv4Type = 0x0800;
	public const ushort ArpType = 0x0806;

	public static bool TryParse(byte[] buffer, int offset, int length, out EthernetHeader header)
	{
		header = default;
		if (buffer == null || offset < 0 || length < HeaderSize || length > MaximumFrameSize || offset > buffer.Length - length)
			return false;

		MacAddress.TryRead(buffer, offset, out var destination);
		MacAddress.TryRead(buffer, offset + 6, out var source);
		header = new EthernetHeader(destination, source, NetworkByteOrder.Read16(buffer, offset + 12));
		return true;
	}

	public static bool TryPrepend(Packet packet, EthernetHeader header)
	{
		if (packet == null || !packet.InUse || packet.Offset < HeaderSize || packet.Length > MaximumFrameSize - HeaderSize)
			return false;

		var padding = MinimumFrameSize - HeaderSize - packet.Length;
		if (padding < 0)
			padding = 0;
		if (padding > packet.Buffer.Length - packet.Offset - packet.Length)
			return false;

		var paddingOffset = packet.Offset + packet.Length;
		packet.TryAppend(padding);
		for (var i = 0; i < padding; i++)
			packet.Buffer[paddingOffset + i] = 0;
		packet.TryPrepend(HeaderSize);
		var offset = packet.Offset;
		header.Destination.Write(packet.Buffer, offset);
		header.Source.Write(packet.Buffer, offset + 6);
		NetworkByteOrder.Write16(packet.Buffer, offset + 12, header.EtherType);
		return true;
	}
}
