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

	public uint TotalBlocks { get; private set; }

	public uint BlockSize => diskController.GetSectorSize(driveNbr);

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

	public override void Probe() => Device.Status = diskController != null && diskController.Open(driveNbr) && diskController.GetTotalSectors(driveNbr) != 0 ? DeviceStatus.Available : DeviceStatus.NotFound;

	public override void Start()
	{
		TotalBlocks = diskController.GetTotalSectors(driveNbr);
		if (TotalBlocks == 0)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		if (!readOnly)
			readOnly = !diskController.CanWrite(driveNbr);

		Device.Status = DeviceStatus.Online;
	}

	public override bool OnInterrupt() => true;

	public byte[] ReadBlock(uint block, uint count)
	{
		ValidateRange(block, count);
		var data = new byte[checked(count * BlockSize)];
		if (!diskController.ReadBlock(driveNbr, block, count, data))
			throw new InvalidOperationException("Disk read failed");
		return data;
	}

	public bool ReadBlock(uint block, uint count, byte[] data)
	{
		ValidateBuffer(block, count, data);
		return diskController.ReadBlock(driveNbr, block, count, data);
	}

	public bool WriteBlock(uint block, uint count, byte[] data)
	{
		ValidateBuffer(block, count, data);
		return !readOnly && diskController.WriteBlock(driveNbr, block, count, data);
	}

	private void ValidateBuffer(uint block, uint count, byte[] data)
	{
		if (data == null)
			throw new ArgumentNullException(nameof(data));
		ValidateRange(block, count);
		var required = checked(count * BlockSize);
		if (data.Length < required)
			throw new ArgumentException("Buffer is too small", nameof(data));
	}

	private void ValidateRange(uint block, uint count)
	{
		if (count == 0)
			throw new ArgumentOutOfRangeException(nameof(count));
		if (block >= TotalBlocks || count > TotalBlocks - block)
			throw new ArgumentOutOfRangeException(nameof(block));
	}
}
