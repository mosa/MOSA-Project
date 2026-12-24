// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;

namespace Mosa.DeviceSystem.Disks;

/// <summary>
/// A device driver for physical disks. It implements the <see cref="IDiskDevice"/> interface.
/// </summary>
public class DiskDeviceDriver : BaseDeviceDriver, IDiskDevice, IDiskIOStatistics
{
	public bool CanWrite => !readOnly;

	public ulong TotalBlocks { get; private set; }

	public uint BlockSize => diskController?.GetSectorSize(driveNbr) ?? 0;

	private IDiskControllerDevice diskController;

	private uint driveNbr;

	private bool readOnly;

	private readonly object statisticsLock = new object();
	private DiskIOStatistics statistics;

	public DiskIOStatistics GetIOStatistics()
	{
		lock (statisticsLock)
			return statistics;
	}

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
		if (diskController == null)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		TotalBlocks = diskController.GetTotalSectors(driveNbr);
		if (TotalBlocks == 0)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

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
		var blockSize = BlockSize;
		var success = diskController != null && data != null && block <= TotalBlocks && count <= TotalBlocks - block && (ulong)data.Length >= (ulong)count * blockSize
			&& diskController.ReadBlock(driveNbr, block, count, data);
		RecordIO(false, success, count, blockSize);
		return success;
	}

	public bool WriteBlock(ulong block, uint count, byte[] data)
	{
		var blockSize = BlockSize;
		var success = !readOnly && diskController != null && data != null && block <= TotalBlocks && count <= TotalBlocks - block && (ulong)data.Length >= (ulong)count * blockSize
			&& diskController.WriteBlock(driveNbr, block, count, data);
		RecordIO(true, success, count, blockSize);
		return success;
	}

	private void RecordIO(bool write, bool success, uint count, uint blockSize)
	{
		lock (statisticsLock)
		{
			unchecked
			{
				if (!success)
				{
					if (write)
						statistics.FailedWrites++;
					else
						statistics.FailedReads++;
				}
				else if (count != 0)
				{
					if (write)
					{
						statistics.WriteOperations++;
						statistics.WrittenBlocks += count;
						statistics.WrittenBytes += (ulong)count * blockSize;
					}
					else
					{
						statistics.ReadOperations++;
						statistics.ReadBlocks += count;
						statistics.ReadBytes += (ulong)count * blockSize;
					}
				}
			}
		}
	}
}
