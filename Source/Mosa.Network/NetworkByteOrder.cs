// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

internal static class NetworkByteOrder
{
	internal static ushort Read16(byte[] buffer, int offset) => (ushort)((buffer[offset] << 8) | buffer[offset + 1]);

	internal static uint Read32(byte[] buffer, int offset) => ((uint)Read16(buffer, offset) << 16) | Read16(buffer, offset + 2);

	internal static void Write16(byte[] buffer, int offset, ushort value)
	{
		buffer[offset] = (byte)(value >> 8);
		buffer[offset + 1] = (byte)value;
	}

	internal static void Write32(byte[] buffer, int offset, uint value)
	{
		Write16(buffer, offset, (ushort)(value >> 16));
		Write16(buffer, offset + 2, (ushort)value);
	}
}
