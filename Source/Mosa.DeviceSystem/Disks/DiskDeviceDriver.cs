// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;

namespace Mosa.DeviceSystem.Disks;

/// <summary>
/// A device driver for physical disks. It implements the <see cref="IDiskDevice"/> interface.
/// </summary>
public class DiskDeviceDriver : BaseDeviceDriver, IDiskDevice
{
	public bool CanWrite => !readOnly;

	public ulong TotalBlocks { get; private set; }

	public uint BlockSize => diskController?.GetSectorSize(driveNbr) ?? 0;

	private IDiskControllerDevice diskController;

	private uint driveNbr;

	private bool readOnly;

	public override void Initialize()
	{
		if (Device.Configuration is not DiskDeviceConfiguration configuration)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		driveNbr = configuration.DriveNbr;
		readOnly = configuration.ReadOnly;

		Device.ComponentID = driveNbr;
		Device.Name = $"{Device.Parent.Name}/Disk{driveNbr}";

		diskController = Device.Parent.DeviceDriver as IDiskControllerDevice;
		if (diskController == null)
			Device.Status = DeviceStatus.Error;
	}

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start()
	{
		if (diskController == null)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		TotalBlocks = diskController.GetTotalSectors(driveNbr);

		if (!readOnly)
			readOnly = !diskController.CanWrite(driveNbr);

		Device.Status = TotalBlocks == 0 ? DeviceStatus.Error : DeviceStatus.Online;
	}

	[Mosa.Runtime.NoSafePoint]
	public override bool OnInterrupt() => true;

	public byte[] ReadBlock(ulong block, uint count)
	{
		var data = new byte[checked((int)((ulong)count * BlockSize))];
		if (!ReadBlock(block, count, data))
			throw new InvalidOperationException("Unable to read the requested disk blocks.");

		return data;
	}

	public bool ReadBlock(ulong block, uint count, byte[] data)
	{
		if (diskController == null || data == null || block > TotalBlocks || count > TotalBlocks - block || (ulong)data.Length < (ulong)count * BlockSize)
			return false;

		return diskController.ReadBlock(driveNbr, block, count, data);
	}

	public bool WriteBlock(ulong block, uint count, byte[] data)
	{
		if (readOnly || diskController == null || data == null || block > TotalBlocks || count > TotalBlocks - block || (ulong)data.Length < (ulong)count * BlockSize)
			return false;

		return diskController.WriteBlock(driveNbr, block, count, data);
	}
}
