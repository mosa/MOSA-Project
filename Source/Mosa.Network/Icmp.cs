// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

public enum IcmpParseResult
{
	Success,
	Malformed,
	BadChecksum
}

public readonly struct IcmpEchoHeader
{
	public byte Type { get; }
	public ushort Identifier { get; }
	public ushort Sequence { get; }

	public IcmpEchoHeader(byte type, ushort identifier, ushort sequence)
	{
		Type = type;
		Identifier = identifier;
		Sequence = sequence;
	}
}

public static class Icmp
{
	public const byte Protocol = 1;
	public const byte EchoReply = 0;
	public const byte EchoRequest = 8;
	public const int EchoHeaderSize = 8;

	public static IcmpParseResult ParseEcho(byte[] buffer, int offset, int length, out IcmpEchoHeader header)
	{
		header = default;
		if (buffer == null || offset < 0 || length < EchoHeaderSize || offset > buffer.Length - length)
			return IcmpParseResult.Malformed;
		if ((buffer[offset] != EchoRequest && buffer[offset] != EchoReply) || buffer[offset + 1] != 0)
			return IcmpParseResult.Malformed;
		InternetChecksum.TryCompute(buffer, offset, length, out var checksum);
		if (checksum != 0)
			return IcmpParseResult.BadChecksum;
		header = new IcmpEchoHeader(buffer[offset], NetworkByteOrder.Read16(buffer, offset + 4), NetworkByteOrder.Read16(buffer, offset + 6));
		return IcmpParseResult.Success;
	}

	public static bool TryPrependEcho(Packet packet, byte type, ushort identifier, ushort sequence)
	{
		if (packet == null || !packet.InUse || packet.Offset < EchoHeaderSize || packet.Length > IPv4.MaximumPacketSize - IPv4.MinimumHeaderSize - EchoHeaderSize || (type != EchoRequest && type != EchoReply))
			return false;
		packet.TryPrepend(EchoHeaderSize);
		var buffer = packet.Buffer;
		var offset = packet.Offset;
		buffer[offset] = type;
		buffer[offset + 1] = 0;
		NetworkByteOrder.Write16(buffer, offset + 2, 0);
		NetworkByteOrder.Write16(buffer, offset + 4, identifier);
		NetworkByteOrder.Write16(buffer, offset + 6, sequence);
		InternetChecksum.TryCompute(buffer, offset, packet.Length, out var checksum);
		NetworkByteOrder.Write16(buffer, offset + 2, checksum);
		return true;
	}
}
