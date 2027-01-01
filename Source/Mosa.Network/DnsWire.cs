// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

public enum DnsParseResult
{
	Success,
	Malformed,
	ServerError,
	NoAnswer
}

/// <summary>Wire-format helpers for DNS IPv4 host queries.</summary>
public static class DnsWire
{
	private const int HeaderSize = 12;

	public static bool TryAppendQuery(Packet packet, ushort identifier, string name)
	{
		if (packet == null || !packet.InUse || string.IsNullOrEmpty(name) || name.Length > 253)
			return false;
		var labelLength = 0;
		var encodedLength = 1;
		for (var i = 0; i < name.Length; i++)
		{
			var ch = name[i];
			if (ch == '.')
			{
				if (labelLength == 0 || labelLength > 63)
					return false;
				encodedLength += labelLength + 1;
				labelLength = 0;
			}
			else
			{
				if (ch <= 0x20 || ch > 0x7E)
					return false;
				labelLength++;
			}
		}
		if (labelLength == 0 || labelLength > 63)
			return false;
		encodedLength += labelLength + 1;
		var messageLength = HeaderSize + encodedLength + 4;
		var offset = packet.Offset + packet.Length;
		if (!packet.TryAppend(messageLength))
			return false;
		var buffer = packet.Buffer;
		for (var i = 0; i < HeaderSize; i++)
			buffer[offset + i] = 0;
		NetworkByteOrder.Write16(buffer, offset, identifier);
		NetworkByteOrder.Write16(buffer, offset + 2, 0x0100);
		NetworkByteOrder.Write16(buffer, offset + 4, 1);
		var write = offset + HeaderSize;
		var labelStart = 0;
		for (var i = 0; i <= name.Length; i++)
		{
			if (i != name.Length && name[i] != '.')
				continue;
			buffer[write++] = (byte)(i - labelStart);
			for (var j = labelStart; j < i; j++)
				buffer[write++] = (byte)name[j];
			labelStart = i + 1;
		}
		buffer[write++] = 0;
		NetworkByteOrder.Write16(buffer, write, 1);
		NetworkByteOrder.Write16(buffer, write + 2, 1);
		return true;
	}

	public static DnsParseResult ParseResponse(byte[] buffer, int offset, int length, ushort identifier, string expectedName, out uint address, out uint ttl)
	{
		address = 0;
		ttl = 0;
		if (buffer == null || offset < 0 || length < HeaderSize || offset > buffer.Length - length || string.IsNullOrEmpty(expectedName))
			return DnsParseResult.Malformed;
		if (NetworkByteOrder.Read16(buffer, offset) != identifier)
			return DnsParseResult.Malformed;
		var flags = NetworkByteOrder.Read16(buffer, offset + 2);
		if ((flags & 0x8000) == 0 || (flags & 0x7800) != 0 || (flags & 0x0200) != 0 || NetworkByteOrder.Read16(buffer, offset + 4) != 1)
			return DnsParseResult.Malformed;
		if ((flags & 15) != 0)
			return DnsParseResult.ServerError;
		var end = offset + length;
		var position = offset + HeaderSize;
		if (!ReadName(buffer, offset, end, ref position, expectedName, out var matches) || !matches || position > end - 4)
			return DnsParseResult.Malformed;
		if (NetworkByteOrder.Read16(buffer, position) != 1 || NetworkByteOrder.Read16(buffer, position + 2) != 1)
			return DnsParseResult.Malformed;
		position += 4;
		var answerCount = NetworkByteOrder.Read16(buffer, offset + 6);
		var found = false;
		uint foundAddress = 0;
		uint foundTtl = 0;
		for (var i = 0; i < answerCount; i++)
		{
			if (!ReadName(buffer, offset, end, ref position, expectedName, out matches) || position > end - 10)
				return DnsParseResult.Malformed;
			var type = NetworkByteOrder.Read16(buffer, position);
			var recordClass = NetworkByteOrder.Read16(buffer, position + 2);
			var recordTtl = NetworkByteOrder.Read32(buffer, position + 4);
			var dataLength = NetworkByteOrder.Read16(buffer, position + 8);
			position += 10;
			if (dataLength > end - position)
				return DnsParseResult.Malformed;
			if (type == 1 && recordClass == 1 && dataLength != 4)
				return DnsParseResult.Malformed;
			if (!found && matches && type == 1 && recordClass == 1)
			{
				found = true;
				foundAddress = NetworkByteOrder.Read32(buffer, position);
				foundTtl = recordTtl;
			}
			position += dataLength;
		}
		if (!found)
			return DnsParseResult.NoAnswer;
		address = foundAddress;
		ttl = foundTtl;
		return DnsParseResult.Success;
	}

	private static bool ReadName(byte[] buffer, int start, int end, ref int position, string expected, out bool matches)
	{
		matches = true;
		var cursor = position;
		var consumed = -1;
		var expandedLength = 1;
		var expectedIndex = 0;
		var first = true;
		while (true)
		{
			if (cursor >= end)
				return false;
			var count = buffer[cursor++];
			if ((count & 0xC0) == 0xC0)
			{
				if (cursor >= end)
					return false;
				var target = start + (((count & 0x3F) << 8) | buffer[cursor++]);
				if (target >= cursor - 2 || target < start)
					return false;
				if (consumed < 0)
					consumed = cursor;
				cursor = target;
				continue;
			}
			if ((count & 0xC0) != 0)
				return false;
			if (count == 0)
			{
				position = consumed < 0 ? cursor : consumed;
				matches = matches && expectedIndex == expected.Length;
				return true;
			}
			expandedLength += count + 1;
			if (expandedLength > 255 || count > end - cursor)
				return false;
			if (!first)
			{
				if (expectedIndex >= expected.Length || expected[expectedIndex] != '.')
					matches = false;
				expectedIndex++;
			}
			first = false;
			for (var i = 0; i < count; i++)
			{
				var actual = buffer[cursor++];
				if (expectedIndex >= expected.Length || Fold(actual) != Fold(expected[expectedIndex]))
					matches = false;
				expectedIndex++;
			}
		}
	}

	private static int Fold(int value) => value >= 'A' && value <= 'Z' ? value + ('a' - 'A') : value;
}
