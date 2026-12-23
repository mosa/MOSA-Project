// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;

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
		// FIXME: Do not create multiple partition devices if this method executed more than once

		var disks = deviceService.GetDevices<IDiskDevice>(DeviceStatus.Online);

		// Find all online disk devices
		foreach (var device in disks)
		{
			var diskDevice = device.DeviceDriver as IDiskDevice;

			foreach (var partition in PartitionTable.Read(diskDevice))
			{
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
