// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceSystem.Services;

/// <summary>
/// Initializes all partitions within a disk.
/// </summary>
public class PartitionService : BaseService
{
	private DeviceService deviceService;

	protected override void Initialize()
	{
		deviceService = ServiceManager.GetFirstService<DeviceService>();
	}

	public void CreatePartitionDevices()
	{
		var disks = deviceService.GetDevices<IDiskDevice>(DeviceStatus.Online);

		// Find all online disk devices
		foreach (var device in disks)
		{
			if (device.DeviceDriver is not IDiskDevice diskDevice)
				continue;

			MasterBootBlock mbr;
			try
			{
				mbr = new MasterBootBlock(diskDevice);
			}
			catch (System.Exception exception)
			{
				HAL.DebugWriteLine("Unable to read partition table: " + exception.Message);
				continue;
			}
			if (!mbr.Valid)
				continue;

			for (var i = 0U; i < MasterBootBlock.MaxPartitions; i++)
			{
				if (mbr.Partitions[i].PartitionType == PartitionType.Empty)
					continue;
				if (mbr.Partitions[i].TotalBlocks == 0 || mbr.Partitions[i].StartLBA > diskDevice.TotalBlocks || mbr.Partitions[i].TotalBlocks > diskDevice.TotalBlocks - mbr.Partitions[i].StartLBA)
					continue;
				if (deviceService.CheckExists(device, mbr.Partitions[i].StartLBA))
					continue;

				var configuration = new DiskPartitionConfiguration
				{
					Index = i,
					StartLBA = mbr.Partitions[i].StartLBA,
					TotalBlocks = mbr.Partitions[i].TotalBlocks,
					ReadOnly = !diskDevice.CanWrite,
				};

				deviceService.Initialize(new PartitionDeviceDriver(), device, true, configuration, null, null);
			}
		}
	}
}
