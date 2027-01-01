// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

public enum UdpParseResult
{
	Success,
	Malformed,
	BadChecksum
}

public readonly struct UdpHeader
{
	public ushort SourcePort { get; }
	public ushort DestinationPort { get; }
	public ushort Length { get; }

	public UdpHeader(ushort sourcePort, ushort destinationPort, ushort length)
	{
		SourcePort = sourcePort;
		DestinationPort = destinationPort;
		Length = length;
	}
}

public static class Udp
{
	public const int HeaderSize = 8;
	public const byte Protocol = 17;

	public static UdpParseResult Parse(byte[] buffer, int offset, int length, uint source, uint destination, out UdpHeader header)
	{
		header = default;
		if (buffer == null || offset < 0 || length < HeaderSize || offset > buffer.Length - length)
			return UdpParseResult.Malformed;
		var udpLength = NetworkByteOrder.Read16(buffer, offset + 4);
		if (udpLength < HeaderSize || udpLength > length)
			return UdpParseResult.Malformed;
		var checksum = NetworkByteOrder.Read16(buffer, offset + 6);
		if (checksum != 0 && ComputeChecksum(buffer, offset, udpLength, source, destination) != 0)
			return UdpParseResult.BadChecksum;
		header = new UdpHeader(NetworkByteOrder.Read16(buffer, offset), NetworkByteOrder.Read16(buffer, offset + 2), udpLength);
		return UdpParseResult.Success;
	}

	public static bool TryPrepend(Packet packet, ushort sourcePort, ushort destinationPort, uint source, uint destination)
	{
		if (packet == null || !packet.InUse || packet.Offset < HeaderSize || packet.Length > IPv4.MaximumPacketSize - IPv4.MinimumHeaderSize - HeaderSize)
			return false;
		packet.TryPrepend(HeaderSize);
		var buffer = packet.Buffer;
		var offset = packet.Offset;
		NetworkByteOrder.Write16(buffer, offset, sourcePort);
		NetworkByteOrder.Write16(buffer, offset + 2, destinationPort);
		NetworkByteOrder.Write16(buffer, offset + 4, (ushort)packet.Length);
		NetworkByteOrder.Write16(buffer, offset + 6, 0);
		var checksum = ComputeChecksum(buffer, offset, packet.Length, source, destination);
		NetworkByteOrder.Write16(buffer, offset + 6, checksum == 0 ? (ushort)0xFFFF : checksum);
		return true;
	}

	private static ushort ComputeChecksum(byte[] buffer, int offset, int length, uint source, uint destination)
	{
		uint sum = (source >> 16) + (source & 0xFFFF) + (destination >> 16) + (destination & 0xFFFF) + Protocol + (uint)length;
		var end = offset + length;
		while (offset + 1 < end)
		{
			sum += NetworkByteOrder.Read16(buffer, offset);
			sum = (sum & 0xFFFF) + (sum >> 16);
			offset += 2;
		}
		if (offset < end)
			sum += (uint)buffer[offset] << 8;
		sum = (sum & 0xFFFF) + (sum >> 16);
		sum = (sum & 0xFFFF) + (sum >> 16);
		return (ushort)~sum;
	}
}
