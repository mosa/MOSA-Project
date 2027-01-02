// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;

namespace Mosa.Utility.BootImage;

/// <summary>Installs the Limine v12 BIOS boot code onto an MBR or GPT disk image.</summary>
public static class LimineV12
{
	private const int SectorSize = 512;
	private const int Stage2Offset = 4096;
	private const int Stage2Limit = 63 * SectorSize;
	private const string ResourceName = "Mosa.Utility.BootImage.limine-v12-bios-hdd.bin";

	/// <summary>Determines whether the boot code is the embedded Limine v12 BIOS payload.</summary>
	public static bool IsBootCode(ReadOnlySpan<byte> bootCode) => bootCode.SequenceEqual(ReadPayload());

	/// <summary>Installs boot code without altering the partition table or partition contents.</summary>
	public static void Deploy(string path)
	{
		using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
		Deploy(stream);
	}

	/// <summary>Installs boot code without altering the partition table or partition contents.</summary>
	public static void Deploy(Stream stream)
	{
		var payload = ReadPayload();
		if (payload.Length <= SectorSize || payload.Length - SectorSize > Stage2Limit - Stage2Offset)
			throw new InvalidDataException("The Limine v12 BIOS payload does not fit in the reserved MBR gap.");

		if (stream.Length < Stage2Limit || stream.Length % SectorSize != 0)
			throw new InvalidDataException("The disk image has an invalid length.");

		var original = new byte[SectorSize];
		stream.Position = 0;
		stream.ReadExactly(original);
		if (BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(510)) != 0xaa55)
			throw new InvalidDataException("The disk image does not have a valid MBR signature.");

		var isGpt = original[450] == 0xee && HasGptHeader(stream);
		var stageOffset = isGpt ? GetGptStageOffset(stream, payload.Length - SectorSize) : Stage2Offset;
		if (!isGpt)
			ValidateMbrPartitions(original, stream.Length);

		var stageStorage = new byte[payload.Length - SectorSize];
		stream.Position = stageOffset;
		stream.ReadExactly(stageStorage);
		if (Array.Exists(stageStorage, value => value != 0))
			throw new InvalidDataException("The Limine BIOS stage storage is not empty.");

		var bootSector = payload.AsSpan(0, SectorSize).ToArray();
		original.AsSpan(218, 6).CopyTo(bootSector.AsSpan(218));
		original.AsSpan(440, 70).CopyTo(bootSector.AsSpan(440));
		BinaryPrimitives.WriteUInt64LittleEndian(bootSector.AsSpan(0x1a4), (ulong)stageOffset);

		stream.Position = stageOffset;
		stream.Write(payload, SectorSize, payload.Length - SectorSize);
		stream.Position = 0;
		stream.Write(bootSector);
		stream.Flush();
	}

	private static byte[] ReadPayload()
	{
		using var payloadStream = typeof(LimineV12).Assembly.GetManifestResourceStream(ResourceName)
			?? throw new InvalidOperationException("The Limine v12 BIOS payload is missing.");
		var payload = new byte[checked((int)payloadStream.Length)];
		payloadStream.ReadExactly(payload);
		return payload;
	}

	private static bool HasGptHeader(Stream stream)
	{
		var signature = new byte[8];
		stream.Position = SectorSize;
		stream.ReadExactly(signature);
		return signature.AsSpan().SequenceEqual("EFI PART"u8);
	}

	// A GPT disk has no MBR gap, so the stage follows the primary partition entry array.
	private static int GetGptStageOffset(Stream stream, int stageLength)
	{
		var header = new byte[SectorSize];
		stream.Position = SectorSize;
		stream.ReadExactly(header);

		var entriesLba = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(72));
		var entryCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(80));
		var entrySize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(84));
		if (entriesLba < 2 || entriesLba > 64 || entryCount == 0 || entryCount > 1024 || entrySize < 128 || entrySize > 512)
			throw new InvalidDataException("The GPT header is invalid.");

		var entries = new byte[entryCount * entrySize];
		var stageOffset = checked((int)(entriesLba * SectorSize + ((ulong)entries.Length + SectorSize - 1) / SectorSize * SectorSize));
		var stageEnd = (ulong)(stageOffset + stageLength);
		if (stageEnd > (ulong)stream.Length)
			throw new InvalidDataException("The disk image has an invalid length.");

		stream.Position = (long)entriesLba * SectorSize;
		stream.ReadExactly(entries);

		var count = 0;
		for (var offset = 0; offset < entries.Length; offset += (int)entrySize)
		{
			if (!entries.AsSpan(offset, 16).ContainsAnyExcept((byte)0))
				continue;

			var firstLba = BinaryPrimitives.ReadUInt64LittleEndian(entries.AsSpan(offset + 32));
			if (firstLba < (stageEnd + SectorSize - 1) / SectorSize)
				throw new InvalidDataException("A GPT partition overlaps the Limine BIOS stage storage.");

			count++;
		}

		if (count == 0)
			throw new InvalidDataException("The GPT must contain a partition.");

		return stageOffset;
	}

	private static void ValidateMbrPartitions(byte[] original, long diskLength)
	{
		var active = false;
		var count = 0;
		for (var index = 0; index < 4; index++)
		{
			var entry = original.AsSpan(446 + index * 16, 16);
			var status = entry[0];
			var type = entry[4];
			var start = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
			var length = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
			if (type == 0 && start == 0 && length == 0 && status == 0)
				continue;

			if ((status != 0 && status != 0x80) || type == 0 || type == 0xee || start < 63 || length == 0 ||
				(ulong)start + length > (ulong)diskLength / SectorSize)
				throw new InvalidDataException("The MBR contains an invalid, protective, or overlapping boot-gap partition.");

			active |= status == 0x80;
			count++;
		}

		if (count == 0 || !active)
			throw new InvalidDataException("The MBR must contain an active partition.");
	}
}
