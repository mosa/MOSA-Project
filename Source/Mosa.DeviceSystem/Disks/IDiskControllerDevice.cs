// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Disks;

/// <summary>
/// An interface used for interacting directly with a disk controller device. It allows operating every disk this controller supports
/// using 64-bit block addresses and capacities.
/// </summary>
public interface IDiskControllerDevice
{
	uint MaximumDriveCount { get; }

	bool Open(uint drive);

	bool Release(uint drive);

	bool ReadBlock(uint drive, ulong block, uint count, byte[] data);

	bool WriteBlock(uint drive, ulong block, uint count, byte[] data);

	uint GetSectorSize(uint drive);

	ulong GetTotalSectors(uint drive);

	bool CanWrite(uint drive);
}
