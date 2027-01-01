// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Disks;

/// <summary>
/// Provides partition-relative block I/O using 64-bit block addresses and lengths.
/// </summary>
public interface IPartitionDevice
{
	ulong StartBlock { get; }

	ulong BlockCount { get; }

	uint BlockSize { get; }

	bool CanWrite { get; }

	byte[] ReadBlock(ulong block, uint count);

	bool ReadBlock(ulong block, uint count, byte[] data);

	bool WriteBlock(ulong block, uint count, byte[] data);
}
