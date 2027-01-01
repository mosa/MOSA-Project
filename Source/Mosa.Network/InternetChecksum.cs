// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

/// <summary>Internet one's-complement checksum over a byte sequence.</summary>
public static class InternetChecksum
{
	public static bool TryCompute(byte[] buffer, int offset, int length, out ushort checksum)
	{
		checksum = 0;
		if (buffer == null || offset < 0 || length < 0 || offset > buffer.Length - length)
			return false;

		uint sum = 0;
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
		checksum = (ushort)~sum;
		return true;
	}
}
