// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.PCI;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.VirtIO.Devices;

/// <summary>
/// VirtIO 1.0 PCI block device using a synchronous, DMA-backed request queue.
/// </summary>
public sealed class VirtIOBlock : BaseDeviceDriver, IDiskControllerDevice
{
	private const ushort RequestQueue = 0;
	private const uint ReadRequest = 0;
	private const uint WriteRequest = 1;
	private const uint FlushRequest = 4;
	private const byte StatusIoError = 1;
	private const byte StatusUnsupported = 2;
	private const uint ReadOnlyFeature = 1u << 5;
	private const uint FlushFeature = 1u << 9;
	private const uint Version1Feature = 1u;
	private const uint RequestHeaderSize = 16;
	private const uint SectorSize = 512;
	private const uint MaximumRequestSectors = 128;
	private const uint CompletionPollLimit = 1_000_000;
	private const uint CapacityReadAttempts = 8;

	private VirtIODevice virtIODevice;
	private VirtIOQueue requestQueue;
	private Pointer requestHeader;
	private Pointer dataBuffer;
	private Pointer statusBuffer;
	private ulong sectorCount;
	private bool readOnly;
	private bool supportsFlush;

	public uint MaximumDriveCount => 1;

	public override void Initialize()
	{
		Device.Name = "VIRTIO_BLOCK";
		virtIODevice = new VirtIODevice(Device);
		virtIODevice.StartInitialize();

		var supportedFeaturesLow = virtIODevice.ReadDeviceFeatures(0);
		var supportedFeaturesHigh = virtIODevice.ReadDeviceFeatures(1);
		if ((supportedFeaturesHigh & Version1Feature) == 0)
			throw new InvalidOperationException("VirtIO block device does not support the required VERSION_1 feature");

		readOnly = (supportedFeaturesLow & ReadOnlyFeature) != 0;
		supportsFlush = (supportedFeaturesLow & FlushFeature) != 0;
		virtIODevice.SelectFeatures(0, supportedFeaturesLow & (ReadOnlyFeature | FlushFeature));
		virtIODevice.SelectFeatures(1, Version1Feature);
		virtIODevice.EndInitialize();

		if (virtIODevice.VirtQueues == null || virtIODevice.VirtQueues.Length <= RequestQueue ||
			virtIODevice.VirtQueues[RequestQueue] == null || virtIODevice.VirtQueues[RequestQueue].Size < 3)
			throw new InvalidOperationException("VirtIO block device has no request queue with three descriptors");

		if (virtIODevice.DeviceConfigurationSize < 8 || virtIODevice.DeviceConfigurationPointer.Size < 8 ||
			virtIODevice.DeviceConfigurationOffset > virtIODevice.DeviceConfigurationPointer.Size - 8)
			throw new InvalidOperationException("VirtIO block device capacity configuration is truncated");

		requestQueue = virtIODevice.VirtQueues[RequestQueue];
		requestHeader = HAL.AllocateDmaMemory(RequestHeaderSize, 16).Address;
		dataBuffer = HAL.AllocateDmaMemory(MaximumRequestSectors * SectorSize, 16).Address;
		statusBuffer = HAL.AllocateDmaMemory(1, 1).Address;
		virtIODevice.Start();
		sectorCount = ReadCapacity();
	}

	public override void Probe() => Device.Status = sectorCount != 0 ? DeviceStatus.Available : DeviceStatus.NotFound;

	public override void Start() => Device.Status = sectorCount != 0 ? DeviceStatus.Online : DeviceStatus.Error;

	public override void Stop() => Device.Status = DeviceStatus.Offline;

	public bool Open(uint drive) => drive == 0 && sectorCount != 0;

	public bool Release(uint drive) => drive == 0;

	public uint GetSectorSize(uint drive) => drive == 0 && sectorCount != 0 ? SectorSize : 0;

	public ulong GetTotalSectors(uint drive) => drive == 0 ? sectorCount : 0;

	public bool CanWrite(uint drive) => drive == 0 && sectorCount != 0 && !readOnly;

	public bool ReadBlock(uint drive, ulong block, uint count, byte[] data) => TransferBlock(false, drive, block, count, data);

	public bool WriteBlock(uint drive, ulong block, uint count, byte[] data) => TransferBlock(true, drive, block, count, data);

	private ulong ReadCapacity()
	{
		for (var attempt = 0u; attempt < CapacityReadAttempts; attempt++)
		{
			var generation = virtIODevice.ReadConfigurationGeneration();
			var capacity = virtIODevice.DeviceConfigurationPointer.Read64(virtIODevice.DeviceConfigurationOffset);
			if (generation == virtIODevice.ReadConfigurationGeneration())
				return capacity;
		}

		return 0;
	}

	private bool TransferBlock(bool write, uint drive, ulong block, uint count, byte[] data)
	{
		if (drive != 0 || data == null || !VirtIOBlockValidation.IsValidRange(sectorCount, block, count) ||
			!VirtIOBlockValidation.TryGetTransferByteCount(count, SectorSize, data.Length, out _))
			return false;

		if (write && readOnly)
			return false;

		if (Device.Status != DeviceStatus.Online || requestQueue == null || !virtIODevice.Initialized)
			return false;

		if (count == 0)
			return true;

		lock (DriverLock)
		{
			if (Device.Status != DeviceStatus.Online)
				return false;

			var sectorsRemaining = count;
			var sectorsCompleted = 0u;
			while (sectorsRemaining != 0)
			{
				var requestSectors = sectorsRemaining < MaximumRequestSectors ? sectorsRemaining : MaximumRequestSectors;
				var requestBytes = requestSectors * SectorSize;
				var byteOffset = sectorsCompleted * SectorSize;

				if (write)
				{
					for (var i = 0u; i < requestBytes; i++)
						dataBuffer.Store8(i, data[(int)(byteOffset + i)]);
				}

				requestHeader.Store32(0, write ? WriteRequest : ReadRequest);
				requestHeader.Store32(4, 0);
				requestHeader.Store64(8, block + sectorsCompleted);
				statusBuffer.Store8(0, byte.MaxValue);

				requestQueue.DescriptorWrite64(0, VirtIOQueueDescriptor.Phys, requestHeader.ToUInt64());
				requestQueue.DescriptorWrite32(0, VirtIOQueueDescriptor.Len, RequestHeaderSize);
				requestQueue.DescriptorWrite16(0, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.HasNext);
				requestQueue.DescriptorWrite16(0, VirtIOQueueDescriptor.NextDescIdx, 1);

				requestQueue.DescriptorWrite64(1, VirtIOQueueDescriptor.Phys, dataBuffer.ToUInt64());
				requestQueue.DescriptorWrite32(1, VirtIOQueueDescriptor.Len, requestBytes);
				requestQueue.DescriptorWrite16(1, VirtIOQueueDescriptor.Flags,
					(ushort)(VirtIOQueueDescriptorFlags.HasNext | (write ? 0 : VirtIOQueueDescriptorFlags.Write)));
				requestQueue.DescriptorWrite16(1, VirtIOQueueDescriptor.NextDescIdx, 2);

				requestQueue.DescriptorWrite64(2, VirtIOQueueDescriptor.Phys, statusBuffer.ToUInt64());
				requestQueue.DescriptorWrite32(2, VirtIOQueueDescriptor.Len, 1);
				requestQueue.DescriptorWrite16(2, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.Write);
				requestQueue.DescriptorWrite16(2, VirtIOQueueDescriptor.NextDescIdx, 0);

				if (!SubmitRequest(write ? 1u : requestBytes + 1))
					return false;

				if (!write)
				{
					for (var i = 0u; i < requestBytes; i++)
						data[(int)(byteOffset + i)] = dataBuffer.Load8(i);
				}

				sectorsCompleted += requestSectors;
				sectorsRemaining -= requestSectors;
			}

			if (write && supportsFlush && !Flush())
				return false;
		}

		return true;
	}

	private bool Flush()
	{
		requestHeader.Store32(0, FlushRequest);
		requestHeader.Store32(4, 0);
		requestHeader.Store64(8, 0UL);
		statusBuffer.Store8(0, byte.MaxValue);

		requestQueue.DescriptorWrite64(0, VirtIOQueueDescriptor.Phys, requestHeader.ToUInt64());
		requestQueue.DescriptorWrite32(0, VirtIOQueueDescriptor.Len, RequestHeaderSize);
		requestQueue.DescriptorWrite16(0, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.HasNext);
		requestQueue.DescriptorWrite16(0, VirtIOQueueDescriptor.NextDescIdx, 1);
		requestQueue.DescriptorWrite64(1, VirtIOQueueDescriptor.Phys, statusBuffer.ToUInt64());
		requestQueue.DescriptorWrite32(1, VirtIOQueueDescriptor.Len, 1);
		requestQueue.DescriptorWrite16(1, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.Write);
		requestQueue.DescriptorWrite16(1, VirtIOQueueDescriptor.NextDescIdx, 0);
		return SubmitRequest(1);
	}

	private bool SubmitRequest(uint minimumLength)
	{
		var previousUsedIndex = requestQueue.UsedRingRead16(VirtIOQueueUsedRing.Index);
		requestQueue.SetHead(0);
		virtIODevice.NotifyQueue(RequestQueue);
		if (!WaitForCompletion(previousUsedIndex, out var usedLength))
			return false;

		var status = statusBuffer.Load8();
		if (!VirtIOBlockValidation.IsSuccessfulStatus(status))
		{
			FailDevice(status == StatusUnsupported
				? "VirtIO block device rejected an unsupported request"
				: status == StatusIoError ? "VirtIO block device reported an I/O error" : "VirtIO block device returned an invalid status");
			return false;
		}

		if (!VirtIOBlockValidation.IsValidCompletion(0, usedLength, minimumLength))
		{
			FailDevice("VirtIO block device completed a request without returning all data");
			return false;
		}

		return true;
	}

	private bool WaitForCompletion(ushort previousUsedIndex, out uint usedLength)
	{
		usedLength = 0;
		var expectedUsedIndex = (ushort)(previousUsedIndex + 1);
		for (var poll = 0u; poll < CompletionPollLimit; poll++)
		{
			var usedIndex = requestQueue.UsedRingRead16(VirtIOQueueUsedRing.Index);
			if (usedIndex != previousUsedIndex)
			{
				if (usedIndex != expectedUsedIndex)
				{
					FailDevice("VirtIO block device returned an unexpected used-ring index");
					return false;
				}

				var elementOffset = (uint)(4 + (previousUsedIndex % requestQueue.Size) * 8);
				var descriptorId = requestQueue.UsedRingRead32(elementOffset);
				usedLength = requestQueue.UsedRingRead32(elementOffset + 4);
				if (!VirtIOBlockValidation.IsValidCompletion(descriptorId, usedLength, 1))
				{
					FailDevice("VirtIO block device returned an invalid used-ring entry");
					return false;
				}

				return true;
			}

			HAL.Yield();
		}

		FailDevice("VirtIO block request timed out");
		return false;
	}

	private void FailDevice(string message)
	{
		HAL.DebugWriteLine(message);
		Device.Status = DeviceStatus.Error;
	}
}
