// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;

namespace Mosa.DeviceSystem.Disks;

/// <summary>
/// An implementation of the <see cref="IPartitionDevice"/> interface, using an <see cref="IDiskDevice"/>.
/// </summary>
public class PartitionDeviceDriver : BaseDeviceDriver, IPartitionDevice
{
	public bool ReadOnly { get; protected set; }

	public ulong StartBlock { get; private set; }

	public ulong BlockCount { get; private set; }

	public uint BlockSize { get; private set; }

	public bool CanWrite => !ReadOnly && diskDevice != null && diskDevice.CanWrite;

	private IDiskDevice diskDevice;

	public override void Initialize()
	{
		if (Device.Configuration is not DiskPartitionConfiguration configuration)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		StartBlock = configuration.StartLBA;
		BlockCount = configuration.TotalBlocks;
		ReadOnly = configuration.ReadOnly;

		diskDevice = Device.Parent.DeviceDriver as IDiskDevice;
		if (diskDevice == null || BlockCount == 0 || StartBlock >= diskDevice.TotalBlocks || BlockCount > diskDevice.TotalBlocks - StartBlock)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		BlockSize = diskDevice.BlockSize;

		Device.ComponentID = StartBlock;
		Device.Name = StartBlock == 0 ? $"{Device.Parent.Name}/Raw" : $"{Device.Parent.Name}/Partition{(configuration.Index + 1)}";
	}

	public override void Probe() => Device.Status = diskDevice != null && BlockCount != 0 ? DeviceStatus.Available : DeviceStatus.NotFound;

	public override void Start() => Device.Status = DeviceStatus.Online;

	[Mosa.Runtime.NoSafePoint]
	public override bool OnInterrupt() => true;

	public byte[] ReadBlock(ulong block, uint count)
	{
		if (!IsRangeValid(block, count))
			throw new InvalidOperationException("The requested blocks are outside the partition.");

		return diskDevice.ReadBlock(block + StartBlock, count);
	}

	public bool ReadBlock(ulong block, uint count, byte[] data) => IsRangeValid(block, count) && diskDevice.ReadBlock(block + StartBlock, count, data);

	public bool WriteBlock(ulong block, uint count, byte[] data) => CanWrite && IsRangeValid(block, count) && diskDevice.WriteBlock(block + StartBlock, count, data);

	private bool IsRangeValid(ulong block, uint count) => block <= BlockCount && count <= BlockCount - block;
}
