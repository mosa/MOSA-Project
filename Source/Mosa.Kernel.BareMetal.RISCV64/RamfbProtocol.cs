// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Allocation-free validation for QEMU fw_cfg and ramfb data.</summary>
internal static class RamfbProtocol
{
	internal const ushort FileDirectorySelector = 0x0019;
	internal const ushort FirstFileSelector = 0x0020;
	internal const uint FileEntrySize = 64;
	internal const uint MaximumFileCount = 256;
	internal const uint ConfigurationSize = 28;
	internal const uint Xrgb8888 = 0x34325258; // DRM_FORMAT_XRGB8888: 'X', 'R', '2', '4'.
	internal const int Width = 640;
	internal const int Height = 480;
	internal const uint Pitch = Width * 4;
	internal const uint FramebufferSize = Pitch * Height;

	internal static ushort ReadUInt16BigEndian(byte first, byte second) => (ushort)((first << 8) | second);

	internal static uint ReadUInt32BigEndian(byte first, byte second, byte third, byte fourth) =>
		(uint)first << 24 | (uint)second << 16 | (uint)third << 8 | fourth;

	internal static bool TryGetDirectorySize(uint count, out uint size)
	{
		size = 0;
		if (count == 0 || count > MaximumFileCount || count > (uint.MaxValue - 4) / FileEntrySize)
			return false;
		size = 4 + count * FileEntrySize;
		return true;
	}

	internal static bool IsFileEntryValid(uint offset, uint size, ushort selector) =>
		offset >= 4 && offset <= size && size - offset >= FileEntrySize && selector >= FirstFileSelector;

	internal static bool NameEquals(byte first, byte second, byte third, byte fourth, byte fifth,
		byte sixth, byte seventh, byte eighth, byte ninth, byte terminator) =>
		first == (byte)'e' && second == (byte)'t' && third == (byte)'c' && fourth == (byte)'/' &&
		fifth == (byte)'r' && sixth == (byte)'a' && seventh == (byte)'m' && eighth == (byte)'f' &&
		ninth == (byte)'b' && terminator == 0;

	internal static bool TryGetFramebufferSize(uint width, uint height, uint pitch, out uint size)
	{
		size = 0;
		if (width == 0 || height == 0 || width > 16384 || height > 16384 || pitch < (ulong)width * 4)
			return false;
		var bytes = (ulong)pitch * height;
		if (bytes > uint.MaxValue)
			return false;
		size = (uint)bytes;
		return true;
	}

	internal static uint AlignToPage(uint size)
	{
		const uint pageSize = 4096;
		return size > uint.MaxValue - (pageSize - 1) ? 0 : (size + pageSize - 1) & ~(pageSize - 1);
	}
}
