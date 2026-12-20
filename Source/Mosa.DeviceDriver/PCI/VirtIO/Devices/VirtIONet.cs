// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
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

	private VirtIODevice virtIODevice;
	private Pointer[] receiveBuffers;
	private Pointer transmitHeader;
	private Pointer transmitBuffer;
	private ushort transmitDescriptor;
	private ushort usedReceiveIndex;
	private byte[] macAddress;

	public byte[] MACAddress => macAddress;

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

		if (!virtIODevice.Initialized)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		macAddress = new byte[6];
		for (var i = 0; i < 6; i++)
			macAddress[i] = virtIODevice.DeviceConfigurationPointer.Read8(virtIODevice.DeviceConfigurationOffset + (uint)i);

		virtIODevice.Start();
		InitializeReceiveQueue();

		transmitHeader = HAL.AllocateDmaMemory(10, 8).Address;
		transmitBuffer = HAL.AllocateDmaMemory(PacketSize, 16).Address;
		Internal.MemorySet(transmitHeader, 0, 10);
		Internal.MemorySet(transmitBuffer, 0, PacketSize);
		transmitDescriptor = 0;
		usedReceiveIndex = 0;
	}

	public override void Probe() => Device.Status = macAddress != null ? DeviceStatus.Available : DeviceStatus.NotFound;

	public override void Start() => Device.Status = DeviceStatus.Online;

	public override void Stop() => Device.Status = DeviceStatus.Offline;

	public bool SendPacket(byte[] packet) => SendPacket(packet, 0, (uint)(packet?.Length ?? 0));

	public bool SendPacket(byte[] packet, uint offset, uint length)
	{
		if (packet == null || length == 0 || length > PacketSize || offset > packet.Length || length > packet.Length - offset)
			return false;

		var queue = virtIODevice.VirtQueues[TransmitQueue];
		var descriptor = (ushort)((transmitDescriptor * 2) % queue.Size);
		var nextDescriptor = (ushort)((descriptor + 1) % queue.Size);

		for (var i = 0u; i < length; i++)
			transmitBuffer.Store8(i, packet[offset + i]);

		queue.DescriptorWrite64(descriptor, VirtIOQueueDescriptor.Phys, transmitHeader.ToUInt64());
		queue.DescriptorWrite32(descriptor, VirtIOQueueDescriptor.Len, 10);
		queue.DescriptorWrite16(descriptor, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.HasNext);
		queue.DescriptorWrite16(descriptor, VirtIOQueueDescriptor.NextDescIdx, nextDescriptor);

		queue.DescriptorWrite64(nextDescriptor, VirtIOQueueDescriptor.Phys, transmitBuffer.ToUInt64());
		queue.DescriptorWrite32(nextDescriptor, VirtIOQueueDescriptor.Len, length);
		queue.DescriptorWrite16(nextDescriptor, VirtIOQueueDescriptor.Flags, 0);
		queue.DescriptorWrite16(nextDescriptor, VirtIOQueueDescriptor.NextDescIdx, 0xFFFF);

		queue.SetHead(descriptor);
		virtIODevice.NotifyQueue(TransmitQueue);
		transmitDescriptor = (ushort)((transmitDescriptor + 1) % (queue.Size / 2));
		return true;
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
		var descriptor = (ushort)queue.UsedRingRead32((uint)(4 + ringIndex * 8));
		var length = queue.UsedRingRead32((uint)(8 + ringIndex * 8));
		usedReceiveIndex++;

		if (descriptor >= receiveBuffers.Length)
			return 0;

		var buffer = receiveBuffers[descriptor];
		if (length < 10 || length > PacketSize)
		{
			queue.DescriptorWrite32(descriptor, VirtIOQueueDescriptor.Len, PacketSize);
			queue.SetHead(descriptor);
			virtIODevice.NotifyQueue(ReceiveQueue);
			return 0;
		}

		length -= 10;
		if (length > packet.Length)
			length = (uint)packet.Length;
		for (var i = 0u; i < length; i++)
			packet[i] = buffer.Load8(i + 10);

		queue.DescriptorWrite64(descriptor, VirtIOQueueDescriptor.Phys, buffer.ToUInt64());
		queue.DescriptorWrite32(descriptor, VirtIOQueueDescriptor.Len, PacketSize);
		queue.DescriptorWrite16(descriptor, VirtIOQueueDescriptor.Flags, VirtIOQueueDescriptorFlags.Write);
		queue.SetHead(descriptor);
		virtIODevice.NotifyQueue(ReceiveQueue);
		return (int)length;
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
