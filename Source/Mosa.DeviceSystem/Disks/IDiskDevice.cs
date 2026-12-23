// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Disks;

/// <summary>
/// An interface used for interacting directly with a disk device. Block addresses and capacity are 64-bit to support LBA48 disks.
/// </summary>
public interface IDiskDevice
{
	bool CanWrite { get; }

	ulong TotalBlocks { get; }

	uint BlockSize { get; }

	byte[] ReadBlock(ulong block, uint count);

	bool ReadBlock(ulong block, uint count, byte[] data);

	bool WriteBlock(ulong block, uint count, byte[] data);
}
