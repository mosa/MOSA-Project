// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Finds etc/ramfb without allocating or trusting directory lengths.</summary>
internal static class RamfbDirectory
{
	internal static bool TryFind<TReader>(ref TReader reader, bool available, out ushort selector, out uint size)
		where TReader : struct, IRamfbFirmwareAccess
	{
		selector = 0;
		size = 0;
		if (!available)
			return false;
		reader.Select(RamfbProtocol.FileDirectorySelector);
		if (!TryReadUInt32(ref reader, out var count) || !RamfbProtocol.TryGetDirectorySize(count, out var directorySize))
			return false;
		reader.Select(RamfbProtocol.FileDirectorySelector);
		if (!TryReadUInt32(ref reader, out _))
			return false;
		for (var index = 0u; index < count; index++)
		{
			var offset = 4 + index * RamfbProtocol.FileEntrySize;
			if (!RamfbProtocol.IsFileEntryValid(offset, directorySize, RamfbProtocol.FirstFileSelector) ||
				!TryReadUInt32(ref reader, out var fileSize) || !TryReadUInt16(ref reader, out var fileSelector) ||
				!TryReadUInt16(ref reader, out _) || !TryReadName(ref reader, out var matches))
				return false;
			if (!RamfbProtocol.IsFileEntryValid(offset, directorySize, fileSelector))
				return false;
			if (matches)
			{
				if (fileSize != RamfbProtocol.ConfigurationSize)
					return false;
				selector = fileSelector;
				size = fileSize;
				return true;
			}
		}
		return false;
	}

	private static bool TryReadUInt16<TReader>(ref TReader reader, out ushort value) where TReader : struct, IRamfbFirmwareAccess
	{
		value = 0;
		if (!reader.TryReadData(out var first) || !reader.TryReadData(out var second))
			return false;
		value = RamfbProtocol.ReadUInt16BigEndian(first, second);
		return true;
	}

	private static bool TryReadUInt32<TReader>(ref TReader reader, out uint value) where TReader : struct, IRamfbFirmwareAccess
	{
		value = 0;
		if (!reader.TryReadData(out var first) || !reader.TryReadData(out var second) ||
			!reader.TryReadData(out var third) || !reader.TryReadData(out var fourth))
			return false;
		value = RamfbProtocol.ReadUInt32BigEndian(first, second, third, fourth);
		return true;
	}

	private static bool TryReadName<TReader>(ref TReader reader, out bool matches) where TReader : struct, IRamfbFirmwareAccess
	{
		matches = true;
		for (var index = 0u; index < 56; index++)
		{
			if (!reader.TryReadData(out var value))
				return false;
			var expected = index < 9 ? (byte)"etc/ramfb"[(int)index] : (byte)0;
			matches &= value == expected;
		}
		return true;
	}
}
