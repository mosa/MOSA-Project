// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;

namespace Mosa.Utility.BootImage;

/// <summary>Installs the Limine v12 BIOS boot code onto an MBR disk image.</summary>
public static class LimineV12
{
	private const int SectorSize = 512;
	private const int Stage2Offset = 4096;
	private const int Stage2Limit = 63 * SectorSize;
	private const string ResourceName = "Mosa.Utility.BootImage.limine-v12-bios-hdd.bin";

	/// <summary>Installs boot code without altering the partition table or partition contents.</summary>
	public static void Deploy(string path)
	{
		using var payloadStream = typeof(LimineV12).Assembly.GetManifestResourceStream(ResourceName)
			?? throw new InvalidOperationException("The Limine v12 BIOS payload is missing.");
		var payload = new byte[checked((int)payloadStream.Length)];
		payloadStream.ReadExactly(payload);
		if (payload.Length <= SectorSize || payload.Length - SectorSize > Stage2Limit - Stage2Offset)
			throw new InvalidDataException("The Limine v12 BIOS payload does not fit in the reserved MBR gap.");

		using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
		if (stream.Length < Stage2Limit || stream.Length % SectorSize != 0)
			throw new InvalidDataException("The disk image has an invalid length.");

		var original = new byte[SectorSize];
		stream.ReadExactly(original);
		if (BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(510)) != 0xaa55)
			throw new InvalidDataException("The disk image does not have a valid MBR signature.");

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
				(ulong)start + length > (ulong)stream.Length / SectorSize)
				throw new InvalidDataException("The MBR contains an invalid, protective, or overlapping boot-gap partition.");

			active |= status == 0x80;
			count++;
		}

		if (count == 0 || !active)
			throw new InvalidDataException("The MBR must contain an active partition.");

		var stageStorage = new byte[payload.Length - SectorSize];
		stream.Position = Stage2Offset;
		stream.ReadExactly(stageStorage);
		if (Array.Exists(stageStorage, value => value != 0))
			throw new InvalidDataException("The Limine BIOS stage storage is not empty.");

		var bootSector = payload.AsSpan(0, SectorSize).ToArray();
		original.AsSpan(218, 6).CopyTo(bootSector.AsSpan(218));
		original.AsSpan(440, 70).CopyTo(bootSector.AsSpan(440));
		BinaryPrimitives.WriteUInt64LittleEndian(bootSector.AsSpan(0x1a4), Stage2Offset);

		stream.Position = Stage2Offset;
		stream.Write(payload, SectorSize, payload.Length - SectorSize);
		stream.Position = 0;
		stream.Write(bootSector);
		stream.Flush();
	}
}
