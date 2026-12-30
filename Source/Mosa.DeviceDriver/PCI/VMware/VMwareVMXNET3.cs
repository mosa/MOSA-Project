// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Network;
using Mosa.DeviceSystem.PCI;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.VMware;

/// <summary>
/// VMware VMXNET3 PCI Ethernet controller using deferred transmit completion and a polling receive queue.
/// </summary>
public class VMwareVMXNET3 : BaseDeviceDriver, INetworkDevice
{
	private const uint RegisterRevision = 0x00;
	private const uint RegisterUptVersion = 0x08;
	private const uint RegisterSharedAddressLow = 0x10;
	private const uint RegisterSharedAddressHigh = 0x18;
	private const uint RegisterCommand = 0x20;
	private const uint RegisterMacLow = 0x28;
	private const uint RegisterMacHigh = 0x30;
	private const uint RegisterInterruptCause = 0x38;
	private const uint RegisterEventCause = 0x40;
	private const uint EventReceiveQueueError = 1u << 0;
	private const uint EventTransmitQueueError = 1u << 1;
	private const uint EventLinkChange = 1u << 2;
	private const uint EventImplementationChange = 1u << 3;
	private const uint EventDebug = 1u << 4;
	private const uint KnownEvents = EventReceiveQueueError | EventTransmitQueueError | EventLinkChange | EventImplementationChange | EventDebug;

	private const uint RegisterTxProducer = 0x600;
	private const uint RegisterRxProducer = 0x800;

	private const uint CommandActivate = 0xCAFE0000;
	private const uint CommandQuiesce = 0xCAFE0001;
	private const uint RevisionOneMask = 1;
	private const uint SharedMagic = 0xBABEFEE1;
	private const uint SharedSize = 800;
	private const uint QueueSize = 32;
	private const uint QueueDescriptorSize = 256;
	private const uint DescriptorSize = 16;
	private const uint PacketBufferSize = 2048;

	private const uint SharedMiscOffset = 8;
	private const uint SharedInterruptConfigOffset = 80;
	private const uint SharedRxFilterOffset = 120;
	private const uint QueueDescriptorTxOffset = 0;
	private const uint QueueDescriptorRxOffset = QueueDescriptorSize;
	private const uint TxControlOffset = QueueDescriptorTxOffset;
	private const uint TxConfigOffset = QueueDescriptorTxOffset + 16;
	private const uint RxConfigOffset = 16;

	private ConstrainedPointer passThroughRegisters;
	private ConstrainedPointer deviceRegisters;
	private Pointer shared;
	private Pointer queueDescriptors;
	private Pointer txDescriptors;
	private Pointer txCompletions;
	private Pointer rxDescriptors;
	private Pointer rxCompletions;
	private Pointer[] receiveBuffers;
	private Pointer[] transmitBuffers;
	private bool[] transmitInFlight;
	private byte[] macAddress;
	private uint txProducer;
	private uint txProducerGeneration;
	private uint txCompletionIndex;
	private uint txCompletionGeneration;
	private uint txInFlightCount;
	private uint rxProducer;
	private uint rxProducerGeneration;
	private uint rxCompletionIndex;
	private uint rxCompletionGeneration;
	private bool initialized;
	private bool started;
	private int deferredInterruptPending;
	private InterruptSpinLock interruptLock;
	private readonly VMXNET3EventQueue interruptEvents = new VMXNET3EventQueue();
	private readonly NetworkDeviceCounters counters = new NetworkDeviceCounters();

	public byte[] MACAddress => macAddress;

	public NetworkDeviceStatistics GetStatistics() => counters.GetSnapshot();

	public override void Initialize()
	{
		Device.Name = "VMwareVMXNET3";

		if (Device.Configuration is not PCIDeviceConfiguration configuration)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		var passThroughBar = configuration.BaseAddresses[0];
		var deviceBar = configuration.BaseAddresses[1];
		if (passThroughBar == null || passThroughBar.Region != AddressType.Memory || passThroughBar.Size < 4096 || !passThroughBar.IsLegacyRepresentable
			|| deviceBar == null || deviceBar.Region != AddressType.Memory || deviceBar.Size < 4096 || !deviceBar.IsLegacyRepresentable)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		passThroughRegisters = HAL.GetPhysicalMemory(passThroughBar.Address, passThroughBar.Size);
		deviceRegisters = HAL.GetPhysicalMemory(deviceBar.Address, deviceBar.Size);
		if (passThroughRegisters.Size < 4096 || deviceRegisters.Size < 4096)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		var revisions = deviceRegisters.Read32(RegisterRevision);
		if ((revisions & RevisionOneMask) == 0)
		{
			Device.Status = DeviceStatus.NotFound;
			return;
		}

		deviceRegisters.Write32(RegisterRevision, RevisionOneMask);
		var uptVersions = deviceRegisters.Read32(RegisterUptVersion);
		if ((uptVersions & RevisionOneMask) == 0)
		{
			Device.Status = DeviceStatus.NotFound;
			return;
		}

		deviceRegisters.Write32(RegisterUptVersion, RevisionOneMask);
		deviceRegisters.Write32(RegisterCommand, CommandQuiesce);
		ReadMACAddress();
		AllocateQueues();
		ConfigureSharedMemory(configuration);
		initialized = true;
	}

	public override void Probe() => Device.Status = initialized ? DeviceStatus.Available : DeviceStatus.NotFound;

	[NoSafePoint]
	public override void Start()
	{
		if (!initialized)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		var state = interruptLock.Enter();
		try
		{
			var address = shared.ToUInt64();
			deviceRegisters.Write32(RegisterSharedAddressLow, (uint)address);
			deviceRegisters.Write32(RegisterSharedAddressHigh, (uint)(address >> 32));
			deviceRegisters.Write32(RegisterCommand, CommandActivate);
			passThroughRegisters.Write32(RegisterRxProducer, rxProducer);
			started = true;
			Device.Status = DeviceStatus.Online;
		}
		finally
		{
			interruptLock.Exit(state);
		}
	}

	[NoSafePoint]
	public override void Stop()
	{
		var state = interruptLock.Enter();
		try
		{
			if (started)
				deviceRegisters.Write32(RegisterCommand, CommandQuiesce);

			started = false;
			Device.Status = DeviceStatus.Offline;
		}
		finally
		{
			interruptLock.Exit(state);
		}
	}

	[NoSafePoint]
	public override bool OnInterrupt()
	{
		var state = interruptLock.Enter();
		try
		{
			var cause = deviceRegisters.Read32(RegisterInterruptCause);
			var events = shared.Load32(VMXNET3EventQueue.SharedEventOffset);

			if (events != 0)
			{
				interruptEvents.Capture(events);
				deviceRegisters.Write32(RegisterEventCause, events);
			}

			if (cause == 0 && events == 0)
				return false;

			Interlocked.Exchange(ref deferredInterruptPending, 1);
			return true;
		}
		finally
		{
			interruptLock.Exit(state);
		}
	}

	public override void OnDeferredInterrupt()
	{
		if (Interlocked.Exchange(ref deferredInterruptPending, 0) == 0)
			return;

		var events = interruptEvents.Drain();

		if ((events & EventReceiveQueueError) != 0)
			HAL.DebugWriteLine("VMXNET3: receive queue error; recovery is not implemented");
		if ((events & EventTransmitQueueError) != 0)
			HAL.DebugWriteLine("VMXNET3: transmit queue error; recovery is not implemented");
		if ((events & EventLinkChange) != 0)
			HAL.DebugWriteLine("VMXNET3: link state changed");
		if ((events & EventImplementationChange) != 0)
			HAL.DebugWriteLine("VMXNET3: device implementation changed");
		if ((events & EventDebug) != 0)
			HAL.DebugWriteLine("VMXNET3: debug event");
		if ((events & ~KnownEvents) != 0)
			HAL.DebugWriteLine("VMXNET3: unknown device event");

		lock (DriverLock)
			ProcessTransmitCompletions();
	}

	public bool SendPacket(byte[] packet) => SendPacket(packet, 0, (uint)(packet?.Length ?? 0));

	public bool SendPacket(byte[] packet, uint offset, uint length)
	{
		if (!started || packet == null || length == 0 || length > PacketBufferSize || offset > packet.Length || length > packet.Length - offset)
		{
			counters.RecordTransmitRejected();
			return false;
		}

		lock (DriverLock)
		{
			ProcessTransmitCompletions();
			if (txInFlightCount >= QueueSize - 1)
			{
				counters.RecordTransmitRejected();
				return false;
			}

			var descriptor = txProducer;
			var descriptorOffset = descriptor * DescriptorSize;
			var buffer = transmitBuffers[descriptor];
			for (var i = 0u; i < length; i++)
				buffer.Store8(i, packet[offset + i]);

			txDescriptors.Store64(descriptorOffset, buffer.ToUInt64());
			txDescriptors.Store32(descriptorOffset + 8, length | (txProducerGeneration << 14));
			txDescriptors.Store32(descriptorOffset + 12, (1u << 12) | (1u << 13));

			transmitInFlight[descriptor] = true;
			txInFlightCount++;
			txProducer++;
			if (txProducer == QueueSize)
			{
				txProducer = 0;
				txProducerGeneration ^= 1;
			}

			passThroughRegisters.Write32(RegisterTxProducer, txProducer);
			counters.RecordTransmit(length);
			return true;
		}
	}

	public int ReceivePacket(byte[] packet)
	{
		if (packet == null)
			return -1;
		if (!started)
			return 0;

		var completionOffset = rxCompletionIndex * DescriptorSize;
		var completionFlags = rxCompletions.Load32(completionOffset + 12);
		if (((completionFlags >> 31) & 1) != rxCompletionGeneration)
			return 0;

		var header = rxCompletions.Load32(completionOffset);
		var descriptor = header & 0xFFF;
		var startOfPacket = (header & (1u << 15)) != 0;
		var endOfPacket = (header & (1u << 14)) != 0;
		var queue = (header >> 16) & 0x3FF;
		var status = rxCompletions.Load32(completionOffset + 8);
		var length = status & 0x3FFF;

		rxCompletionIndex++;
		if (rxCompletionIndex == QueueSize)
		{
			rxCompletionIndex = 0;
			rxCompletionGeneration ^= 1;
		}

		if (descriptor >= QueueSize)
		{
			counters.RecordReceiveError();
			return 0;
		}

		var receiveBuffer = receiveBuffers[descriptor];
		if (receiveBuffer.IsNull)
		{
			counters.RecordReceiveError();
			return 0;
		}

		var result = 0;
		if (startOfPacket && endOfPacket && queue == 0 && (status & (1u << 14)) == 0)
		{
			if (length > packet.Length)
				result = -1;
			else
			{
				for (var i = 0u; i < length; i++)
					packet[i] = receiveBuffer.Load8(i);
				result = (int)length;
			}
		}

		receiveBuffers[descriptor] = default;
		RepostReceiveBuffer(receiveBuffer);
		if (result > 0)
			counters.RecordReceive((uint)result);
		else
			counters.RecordReceiveError();
		return result;
	}

	private void ReadMACAddress()
	{
		var low = deviceRegisters.Read32(RegisterMacLow);
		var high = deviceRegisters.Read32(RegisterMacHigh);
		macAddress = new byte[]
		{
			(byte)low,
			(byte)(low >> 8),
			(byte)(low >> 16),
			(byte)(low >> 24),
			(byte)high,
			(byte)(high >> 8)
		};
	}

	private void AllocateQueues()
	{
		shared = HAL.AllocateDmaMemory(SharedSize, 8).Address;
		queueDescriptors = HAL.AllocateDmaMemory(QueueDescriptorSize * 2, 128).Address;
		txDescriptors = HAL.AllocateDmaMemory(QueueSize * DescriptorSize, 512).Address;
		txCompletions = HAL.AllocateDmaMemory(QueueSize * DescriptorSize, 512).Address;
		rxDescriptors = HAL.AllocateDmaMemory(QueueSize * DescriptorSize, 512).Address;
		rxCompletions = HAL.AllocateDmaMemory(QueueSize * DescriptorSize, 512).Address;

		receiveBuffers = new Pointer[QueueSize];
		transmitBuffers = new Pointer[QueueSize];
		transmitInFlight = new bool[QueueSize];

		Internal.MemorySet(shared, 0, SharedSize);
		Internal.MemorySet(queueDescriptors, 0, QueueDescriptorSize * 2);
		Internal.MemorySet(txDescriptors, 0, QueueSize * DescriptorSize);
		Internal.MemorySet(txCompletions, 0, QueueSize * DescriptorSize);
		Internal.MemorySet(rxDescriptors, 0, QueueSize * DescriptorSize);
		Internal.MemorySet(rxCompletions, 0, QueueSize * DescriptorSize);

		for (uint i = 0; i < QueueSize; i++)
		{
			transmitBuffers[i] = HAL.AllocateDmaMemory(PacketBufferSize, 16).Address;
			Internal.MemorySet(transmitBuffers[i], 0, PacketBufferSize);
		}

		for (uint i = 0; i < QueueSize - 1; i++)
		{
			receiveBuffers[i] = HAL.AllocateDmaMemory(PacketBufferSize, 16).Address;
			Internal.MemorySet(receiveBuffers[i], 0, PacketBufferSize);
			WriteReceiveDescriptor(i, receiveBuffers[i], 1);
		}

		txProducer = 0;
		txProducerGeneration = 1;
		txCompletionIndex = 0;
		txCompletionGeneration = 1;
		txInFlightCount = 0;
		rxProducer = QueueSize - 1;
		rxProducerGeneration = 1;
		rxCompletionIndex = 0;
		rxCompletionGeneration = 1;
	}

	private void ConfigureSharedMemory(PCIDeviceConfiguration configuration)
	{
		var sharedPointer = new Pointer(shared.ToUInt64());
		var queuePointer = new Pointer(queueDescriptors.ToUInt64());
		var txPointer = new Pointer(txDescriptors.ToUInt64());
		var txCompletionPointer = new Pointer(txCompletions.ToUInt64());
		var rxPointer = new Pointer(rxDescriptors.ToUInt64());
		var rxCompletionPointer = new Pointer(rxCompletions.ToUInt64());
		var txQueuePointer = queuePointer;
		var rxQueuePointer = queuePointer + QueueDescriptorRxOffset;

		sharedPointer.Store32(0, SharedMagic);
		sharedPointer.Store32(4, SharedSize);

		var misc = SharedMiscOffset;
		sharedPointer.Store32(misc, 0x00010000);
		sharedPointer.Store32(misc + 4, 2 | (1u << 2));
		sharedPointer.Store32(misc + 8, 1);
		sharedPointer.Store32(misc + 12, 1);
		sharedPointer.Store64(misc + 16, 0);
		sharedPointer.Store64(misc + 24, 0);
		sharedPointer.Store64(misc + 32, queueDescriptors.ToUInt64());
		sharedPointer.Store32(misc + 40, 0);
		sharedPointer.Store32(misc + 44, QueueDescriptorSize * 2);
		sharedPointer.Store32(misc + 48, 1500);
		sharedPointer.Store16(misc + 52, 1);
		sharedPointer.Store8(misc + 54, 1);
		sharedPointer.Store8(misc + 55, 1);

		sharedPointer.Store8(SharedInterruptConfigOffset + 1, 1);
		sharedPointer.Store8(SharedInterruptConfigOffset + 2, 0);
		sharedPointer.Store32(SharedInterruptConfigOffset + 28, 1);
		sharedPointer.Store32(SharedRxFilterOffset, 0x05);

		WriteTxQueueConfiguration(txQueuePointer, txPointer, txCompletionPointer);
		WriteRxQueueConfiguration(rxQueuePointer, rxPointer, rxCompletionPointer);
	}

	private void WriteTxQueueConfiguration(Pointer queue, Pointer descriptors, Pointer completions)
	{
		queue.Store32(TxControlOffset + 4, 1);
		queue.Store64(TxConfigOffset, descriptors.ToUInt64());
		queue.Store64(TxConfigOffset + 16, completions.ToUInt64());
		queue.Store32(TxConfigOffset + 40, QueueSize);
		queue.Store32(TxConfigOffset + 44, 0);
		queue.Store32(TxConfigOffset + 48, QueueSize);
		queue.Store32(TxConfigOffset + 52, 0);
		queue.Store8(TxConfigOffset + 56, 0);
	}

	private void WriteRxQueueConfiguration(Pointer queue, Pointer descriptors, Pointer completions)
	{
		queue.Store64(RxConfigOffset, descriptors.ToUInt64());
		queue.Store64(RxConfigOffset + 16, completions.ToUInt64());
		queue.Store32(RxConfigOffset + 40, QueueSize);
		queue.Store32(RxConfigOffset + 44, 0);
		queue.Store32(RxConfigOffset + 48, QueueSize);
		queue.Store32(RxConfigOffset + 52, 0);
		queue.Store8(RxConfigOffset + 56, 0);
	}

	private void WriteReceiveDescriptor(uint index, Pointer buffer, uint generation)
	{
		var offset = index * DescriptorSize;
		rxDescriptors.Store64(offset, buffer.ToUInt64());
		rxDescriptors.Store32(offset + 8, PacketBufferSize | (generation << 31));
	}

	private void RepostReceiveBuffer(Pointer buffer)
	{
		WriteReceiveDescriptor(rxProducer, buffer, rxProducerGeneration);
		receiveBuffers[rxProducer] = buffer;

		rxProducer++;
		if (rxProducer == QueueSize)
		{
			rxProducer = 0;
			rxProducerGeneration ^= 1;
		}

		passThroughRegisters.Write32(RegisterRxProducer, rxProducer);
	}

	private void ProcessTransmitCompletions()
	{
		while (txInFlightCount != 0)
		{
			var offset = txCompletionIndex * DescriptorSize;
			var flags = txCompletions.Load32(offset + 12);
			if (((flags >> 31) & 1) != txCompletionGeneration)
				return;

			var descriptor = txCompletions.Load32(offset) & 0xFFF;
			if (descriptor < QueueSize && transmitInFlight[descriptor])
			{
				transmitInFlight[descriptor] = false;
				txInFlightCount--;
			}

			txCompletionIndex++;
			if (txCompletionIndex == QueueSize)
			{
				txCompletionIndex = 0;
				txCompletionGeneration ^= 1;
			}
		}
	}
}
