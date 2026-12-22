// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

public enum IPv4ParseResult
{
	Success,
	Malformed,
	BadChecksum,
	Fragment,
	Expired
}

public readonly struct IPv4Header
{
	public uint Source { get; }
	public uint Destination { get; }
	public byte Protocol { get; }
	public byte TimeToLive { get; }
	public ushort Identification { get; }
	public int HeaderLength { get; }
	public int TotalLength { get; }

	public IPv4Header(uint source, uint destination, byte protocol, byte timeToLive, ushort identification, int headerLength, int totalLength)
	{
		Source = source;
		Destination = destination;
		Protocol = protocol;
		TimeToLive = timeToLive;
		Identification = identification;
		HeaderLength = headerLength;
		TotalLength = totalLength;
	}
}

public static class IPv4
{
	public const int MinimumHeaderSize = 20;
	public const int MaximumPacketSize = 1500;

	public static IPv4ParseResult Parse(byte[] buffer, int offset, int length, out IPv4Header header)
	{
		header = default;
		if (buffer == null || offset < 0 || length < MinimumHeaderSize || offset > buffer.Length - length)
			return IPv4ParseResult.Malformed;
		var version = buffer[offset] >> 4;
		var headerLength = (buffer[offset] & 15) * 4;
		var totalLength = NetworkByteOrder.Read16(buffer, offset + 2);
		if (version != 4 || headerLength < MinimumHeaderSize || headerLength > length || totalLength < headerLength || totalLength > length || totalLength > MaximumPacketSize)
			return IPv4ParseResult.Malformed;
		InternetChecksum.TryCompute(buffer, offset, headerLength, out var checksum);
		if (checksum != 0)
			return IPv4ParseResult.BadChecksum;
		var flagsAndOffset = NetworkByteOrder.Read16(buffer, offset + 6);
		if ((flagsAndOffset & 0x8000) != 0)
			return IPv4ParseResult.Malformed;
		if ((flagsAndOffset & 0x3FFF) != 0)
			return IPv4ParseResult.Fragment;
		if (buffer[offset + 8] == 0)
			return IPv4ParseResult.Expired;
		header = new IPv4Header(NetworkByteOrder.Read32(buffer, offset + 12), NetworkByteOrder.Read32(buffer, offset + 16), buffer[offset + 9], buffer[offset + 8], NetworkByteOrder.Read16(buffer, offset + 4), headerLength, totalLength);
		return IPv4ParseResult.Success;
	}

	public static bool TryPrepend(Packet packet, uint source, uint destination, byte protocol, byte timeToLive, ushort identification)
	{
		if (packet == null || !packet.InUse || packet.Offset < MinimumHeaderSize || packet.Length > MaximumPacketSize - MinimumHeaderSize || timeToLive == 0)
			return false;
		packet.TryPrepend(MinimumHeaderSize);
		var buffer = packet.Buffer;
		var offset = packet.Offset;
		buffer[offset] = 0x45;
		buffer[offset + 1] = 0;
		NetworkByteOrder.Write16(buffer, offset + 2, (ushort)packet.Length);
		NetworkByteOrder.Write16(buffer, offset + 4, identification);
		NetworkByteOrder.Write16(buffer, offset + 6, 0x4000);
		buffer[offset + 8] = timeToLive;
		buffer[offset + 9] = protocol;
		NetworkByteOrder.Write16(buffer, offset + 10, 0);
		NetworkByteOrder.Write32(buffer, offset + 12, source);
		NetworkByteOrder.Write32(buffer, offset + 16, destination);
		InternetChecksum.TryCompute(buffer, offset, MinimumHeaderSize, out var checksum);
		NetworkByteOrder.Write16(buffer, offset + 10, checksum);
		return true;
	}

	public static uint NextHop(uint destination, uint address, uint mask, uint gateway)
	{
		return (destination & mask) == (address & mask) ? destination : gateway;
	}
}
