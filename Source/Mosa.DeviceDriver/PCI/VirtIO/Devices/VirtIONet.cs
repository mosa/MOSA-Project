// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Network;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.VirtIO.Devices;

/// <summary>
/// VirtIO 1.0 PCI network controller.
/// </summary>
public class VirtIONet : BaseDeviceDriver, INetworkDevice
{
	private const ushort ReceiveQueue = 0;
	private const ushort TransmitQueue = 1;
	private const uint PacketSize = 2048;
	private const uint HeaderSize = 12;

	private VirtIODevice virtIODevice;
	private Pointer[] receiveBuffers;
	private Pointer[] transmitBuffers;
	private bool[] transmitInFlight;
	private ushort usedTransmitIndex;
	private ushort usedReceiveIndex;
	private int deferredInterruptPending;
	private byte[] macAddress;
	private readonly NetworkDeviceCounters counters = new NetworkDeviceCounters();

	public byte[] MACAddress => macAddress;

	public NetworkDeviceStatistics GetStatistics() => counters.GetSnapshot();

	public override void Initialize()
	{
		Device.Name = "VIRTIO_NET";
		virtIODevice = new VirtIODevice(Device);
		virtIODevice.StartInitialize();

		const uint macFeature = 1u << 5;
		const uint version1Feature = 1u;
		var supportedFeaturesLow = virtIODevice.ReadDeviceFeatures(0);
		var supportedFeaturesHigh = virtIODevice.ReadDeviceFeatures(1);
		if ((supportedFeaturesLow & macFeature) == 0)
			throw new InvalidOperationException("VirtIO network device does not support the required MAC feature");
		if ((supportedFeaturesHigh & version1Feature) == 0)
			throw new InvalidOperationException("VirtIO network device does not support the required VERSION_1 feature");

		virtIODevice.SelectFeatures(0, macFeature);
		virtIODevice.SelectFeatures(1, version1Feature);
		virtIODevice.EndInitialize();

		macAddress = new byte[6];
		for (var i = 0; i < 6; i++)
			macAddress[i] = virtIODevice.DeviceConfigurationPointer.Read8(virtIODevice.DeviceConfigurationOffset + (uint)i);

		InitializeTransmitQueue();
		virtIODevice.Start();
		InitializeReceiveQueue();
		usedTransmitIndex = 0;
		usedReceiveIndex = 0;
	}

	public override void Probe() => Device.Status = macAddress != null ? DeviceStatus.Available : DeviceStatus.NotFound;

	public override void Start() => Device.Status = DeviceStatus.Online;

	public override void Stop() => Device.Status = DeviceStatus.Offline;

	[NoSafePoint]
	public override bool OnInterrupt()
	{
		if (virtIODevice.ReadInterruptStatus() == 0)
			return false;

		Interlocked.Exchange(ref deferredInterruptPending, 1);
		return true;
	}

	public override void OnDeferredInterrupt()
	{
		if (Interlocked.Exchange(ref deferredInterruptPending, 0) == 0)
			return;

		lock (DriverLock)
			ProcessTransmitCompletions();
	}

	public bool SendPacket(byte[] packet) => SendPacket(packet, 0, (uint)(packet?.Length ?? 0));

	public bool SendPacket(byte[] packet, uint offset, uint length)
	{
		if (packet == null || length == 0 || length > PacketSize || offset > packet.Length || length > packet.Length - offset)
		{
			counters.RecordTransmitRejected();
			return false;
		}

		lock (DriverLock)
		{
			if (!ProcessTransmitCompletions())
			{
				counters.RecordTransmitRejected();
				return false;
			}

			var queue = virtIODevice.VirtQueues[TransmitQueue];
			ushort descriptor = 0;
			while (descriptor < transmitInFlight.Length && transmitInFlight[descriptor])
				descriptor++;
			if (descriptor == transmitInFlight.Length || Device.Status == DeviceStatus.Error)
			{
				counters.RecordTransmitRejected();
				return false;
			}

			var buffer = transmitBuffers[descriptor];
			for (var i = 0u; i < length; i++)
				buffer.Store8(HeaderSize + i, packet[offset + i]);

			queue.DescriptorWrite64(descriptor, VirtIOQueueDescriptor.Phys, buffer.ToUInt64());
			queue.DescriptorWrite32(descriptor, VirtIOQueueDescriptor.Len, HeaderSize + length);
			queue.DescriptorWrite16(descriptor, VirtIOQueueDescriptor.Flags, 0);
			queue.DescriptorWrite16(descriptor, VirtIOQueueDescriptor.NextDescIdx, 0);

			transmitInFlight[descriptor] = true;
			queue.SetHead(descriptor);
			virtIODevice.NotifyQueue(TransmitQueue);
			counters.RecordTransmit(length);
			return true;
		}
	}

	public int ReceivePacket(byte[] packet)
	{
		if (packet == null)
			return -1;

		var queue = virtIODevice.VirtQueues[ReceiveQueue];
		var currentIndex = queue.UsedRingRead16(VirtIOQueueUsedRing.Index);
		if (usedReceiveIndex == currentIndex)
			return 0;

		var ringIndex = usedReceiveIndex % queue.Size;
		var descriptorId = queue.UsedRingRead32((uint)(4 + ringIndex * 8));
		var length = queue.UsedRingRead32((uint)(8 + ringIndex * 8));
		usedReceiveIndex++;

		if (descriptorId >= receiveBuffers.Length)
		{
			counters.RecordReceiveError();
			return -1;
		}

		var descriptor = (ushort)descriptorId;
		var buffer = receiveBuffers[descriptor];
		var valid = length > HeaderSize && length <= PacketSize && length - HeaderSize <= packet.Length;
		if (valid)
		{
			length -= HeaderSize;
			for (var i = 0u; i < length; i++)
				packet[i] = buffer.Load8(i + HeaderSize);
		}

		queue.DescriptorWrite64(descriptor, VirtIOQueueDescriptor.Phys, buffer.ToUInt64());
		queue.DescriptorWrite32(descriptor, VirtIOQueueDescriptor.Len, PacketSize);
		queue.DescriptorWrite16(descriptor, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.Write);
		queue.SetHead(descriptor);
		virtIODevice.NotifyQueue(ReceiveQueue);
		if (valid)
			counters.RecordReceive(length);
		else
			counters.RecordReceiveError();
		return valid ? (int)length : -1;
	}

	private bool ProcessTransmitCompletions()
	{
		var queue = virtIODevice.VirtQueues[TransmitQueue];
		var completedIndex = queue.UsedRingRead16(VirtIOQueueUsedRing.Index);
		while (usedTransmitIndex != completedIndex)
		{
			var completed = queue.UsedRingRead32((uint)(4 + (usedTransmitIndex % queue.Size) * 8));
			usedTransmitIndex++;
			if (completed >= transmitInFlight.Length || !transmitInFlight[completed])
			{
				HAL.DebugWriteLine("VirtIO network device returned an invalid transmit descriptor");
				Device.Status = DeviceStatus.Error;
				return false;
			}
			transmitInFlight[completed] = false;
		}

		return true;
	}

	private void InitializeTransmitQueue()
	{
		var queue = virtIODevice.VirtQueues[TransmitQueue];
		var count = queue.Size < 16 ? queue.Size : (ushort)16;
		transmitBuffers = new Pointer[count];
		transmitInFlight = new bool[count];
		for (var i = 0; i < count; i++)
		{
			transmitBuffers[i] = HAL.AllocateDmaMemory(HeaderSize + PacketSize, 16).Address;
			Internal.MemorySet(transmitBuffers[i], 0, HeaderSize + PacketSize);
		}
	}

	private void InitializeReceiveQueue()
	{
		var queue = virtIODevice.VirtQueues[ReceiveQueue];
		var count = queue.Size < 16 ? queue.Size : (ushort)16;
		receiveBuffers = new Pointer[count];

		for (ushort i = 0; i < count; i++)
		{
			receiveBuffers[i] = HAL.AllocateDmaMemory(PacketSize, 16).Address;
			Internal.MemorySet(receiveBuffers[i], 0, PacketSize);

			queue.DescriptorWrite64(i, VirtIOQueueDescriptor.Phys, receiveBuffers[i].ToUInt64());
			queue.DescriptorWrite32(i, VirtIOQueueDescriptor.Len, PacketSize);
			queue.DescriptorWrite16(i, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.Write);
			queue.SetHead(i);
			virtIODevice.NotifyQueue(ReceiveQueue);
		}
	}
}
