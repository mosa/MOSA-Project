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

			GenericPartition[] partitions;
			try
			{
				partitions = PartitionTable.Read(diskDevice);
			}
			catch (System.Exception exception)
			{
				HAL.DebugWriteLine("Unable to read partition table: " + exception.Message);
				continue;
			}

			foreach (var partition in partitions)
			{
				if (deviceService.CheckExists(device, partition.StartLBA))
					continue;

				var configuration = new DiskPartitionConfiguration
				{
					Index = partition.Index,
					StartLBA = partition.StartLBA,
					TotalBlocks = partition.TotalBlocks,
					ReadOnly = partition.ReadOnly || !diskDevice.CanWrite,
				};

				deviceService.Initialize(new PartitionDeviceDriver(), device, true, configuration, null, null);
			}
		}
	}
}
