// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Network;
using Mosa.DeviceSystem.PCI;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.Intel;

/// <summary>
/// Intel 82540EM (e1000) PCI Ethernet controller.
/// </summary>
public class IntelEthernetController82540EM : BaseDeviceDriver, INetworkDevice
{
	private const uint RingSize = 16;
	private const uint BufferSize = 2048;

	private const uint Ctrl = 0x0000;
	private const uint Icr = 0x00C0;
	private const uint Ims = 0x00D0;
	private const uint Imc = 0x00D8;
	private const uint InterruptTransmitDescriptorWritten = 1u << 0;
	private const uint InterruptReceiveTimer = 1u << 7;
	private const uint Rctl = 0x0100;
	private const uint Tctl = 0x0400;
	private const uint Tipg = 0x0410;
	private const uint RdBaseLow = 0x2800;
	private const uint RdBaseHigh = 0x2804;
	private const uint RdLength = 0x2808;
	private const uint RdHead = 0x2810;
	private const uint RdTail = 0x2818;
	private const uint TdBaseLow = 0x3800;
	private const uint TdBaseHigh = 0x3804;
	private const uint TdLength = 0x3808;
	private const uint TdHead = 0x3810;
	private const uint TdTail = 0x3818;

	private ConstrainedPointer registers;
	private Pointer receiveDescriptors;
	private Pointer transmitDescriptors;
	private Pointer[] receiveBuffers;
	private Pointer[] transmitBuffers;
	private bool[] transmitInFlight;
	private uint receiveIndex;
	private uint transmitIndex;
	private int deferredInterruptPending;
	private InterruptSpinLock interruptLock;
	private bool discardingReceive;
	private byte[] macAddress;
	private readonly NetworkDeviceCounters counters = new NetworkDeviceCounters();

	public byte[] MACAddress => macAddress;

	public NetworkDeviceStatistics GetStatistics() => counters.GetSnapshot();

	public override void Initialize()
	{
		Device.Name = "Intel82540EM";

		if (Device.Configuration is not PCIDeviceConfiguration configuration
			|| Device.Resources == null
			|| Device.Resources.AddressRegions.Count == 0)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		if (configuration.BaseAddresses[0] == null
			|| configuration.BaseAddresses[0].Region != AddressType.Memory
			|| !configuration.BaseAddresses[0].IsLegacyRepresentable
			|| configuration.BaseAddresses[0].Size < 0x5408)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		registers = Device.Resources.GetMemory(0);
		if (registers.Size < 0x5408)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		registers.Write32(Imc, 0xFFFFFFFF);
		registers.Read32(Icr);

		InitializeMACAddress();
		InitializeDescriptors();
	}

	public override void Probe() => Device.Status = macAddress != null ? DeviceStatus.Available : DeviceStatus.NotFound;

	[NoSafePoint]
	public override void Start()
	{
		var state = interruptLock.Enter();
		try
		{
			registers.Write32(Imc, 0xFFFFFFFF);
			registers.Read32(Icr);
			registers.Write32(Rctl, 0x04008002);
			registers.Write32(Tctl, 0x000401FA);
			registers.Write32(Tipg, 0x0060200A);
			registers.Write32(Ctrl, registers.Read32(Ctrl) | 0x00000042);
			Device.Status = DeviceStatus.Online;
		}
		finally
		{
			interruptLock.Exit(state);
		}
	}

	[NoSafePoint]
	public override void OnInterruptRegistered()
	{
		if (Device.Resources.IRQ == 0 || Device.Resources.IRQ >= 16)
		{
			HAL.DebugWriteLine("Intel82540EM: unsupported IRQ; interrupts remain masked");
			return;
		}

		var state = interruptLock.Enter();
		try
		{
			if (Device.Status == DeviceStatus.Online)
				registers.Write32(Ims, InterruptTransmitDescriptorWritten | InterruptReceiveTimer);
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
			registers.Write32(Imc, 0xFFFFFFFF);
			registers.Read32(Icr);
			registers.Write32(Rctl, registers.Read32(Rctl) & ~2u);
			registers.Write32(Tctl, registers.Read32(Tctl) & ~2u);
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
			if (registers.Read32(Icr) == 0)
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

		lock (DriverLock)
			ProcessTransmitCompletions();
	}

	public bool SendPacket(byte[] packet) => SendPacket(packet, 0, (uint)(packet?.Length ?? 0));

	public bool SendPacket(byte[] packet, uint offset, uint length)
	{
		if (packet == null || offset > packet.Length || length > packet.Length - offset || length == 0 || length > BufferSize)
		{
			counters.RecordTransmitRejected();
			return false;
		}

		lock (DriverLock)
		{
			ProcessTransmitCompletions();
			if (transmitInFlight[transmitIndex])
			{
				counters.RecordTransmitRejected();
				return false;
			}

			var descriptorOffset = transmitIndex * 16;
			var buffer = transmitBuffers[transmitIndex];
			for (var i = 0u; i < length; i++)
				buffer.Store8(i, packet[offset + i]);

			var address = buffer.ToUInt64();
			transmitDescriptors.Store64(descriptorOffset, address);
			transmitDescriptors.Store16(descriptorOffset + 8, (ushort)length);
			transmitDescriptors.Store8(descriptorOffset + 10, 0);
			transmitDescriptors.Store8(descriptorOffset + 11, 0x0B);
			transmitDescriptors.Store16(descriptorOffset + 12, 0);
			transmitDescriptors.Store16(descriptorOffset + 14, 0);

			transmitInFlight[transmitIndex] = true;
			transmitIndex = (transmitIndex + 1) % RingSize;
			registers.Write32(TdTail, transmitIndex);
			counters.RecordTransmit(length);
			return true;
		}
	}

	public int ReceivePacket(byte[] packet)
	{
		if (packet == null)
			return -1;

		var descriptorOffset = receiveIndex * 16;
		var status = receiveDescriptors.Load8(descriptorOffset + 12);
		if ((status & 1) == 0)
			return 0;

		var length = receiveDescriptors.Load16(descriptorOffset + 8);
		var endOfPacket = (status & 2) != 0;
		var valid = !discardingReceive && endOfPacket && receiveDescriptors.Load8(descriptorOffset + 13) == 0
			&& length != 0 && length <= BufferSize && length <= packet.Length;
		discardingReceive = !endOfPacket;
		if (valid)
		{
			var buffer = receiveBuffers[receiveIndex];
			for (var i = 0; i < length; i++)
				packet[i] = buffer.Load8((uint)i);
		}

		receiveDescriptors.Store8(descriptorOffset + 12, 0);
		registers.Write32(RdTail, receiveIndex);
		receiveIndex = (receiveIndex + 1) % RingSize;
		if (valid)
			counters.RecordReceive(length);
		else
			counters.RecordReceiveError();
		return valid ? length : -1;
	}

	private void ProcessTransmitCompletions()
	{
		for (uint index = 0; index < RingSize; index++)
			if (transmitInFlight[index] && (transmitDescriptors.Load8(index * 16 + 12) & 1) != 0)
				transmitInFlight[index] = false;
	}

	private void InitializeMACAddress()
	{
		var ral = registers.Read32(0x5400);
		var rah = registers.Read32(0x5404);
		macAddress = new byte[]
		{
			(byte)ral,
			(byte)(ral >> 8),
			(byte)(ral >> 16),
			(byte)(ral >> 24),
			(byte)rah,
			(byte)(rah >> 8)
		};
	}

	private void InitializeDescriptors()
	{
		receiveDescriptors = HAL.AllocateDmaMemory(RingSize * 16, 16).Address;
		transmitDescriptors = HAL.AllocateDmaMemory(RingSize * 16, 16).Address;
		receiveBuffers = new Pointer[RingSize];
		transmitBuffers = new Pointer[RingSize];
		transmitInFlight = new bool[RingSize];

		Internal.MemorySet(receiveDescriptors, 0, RingSize * 16);
		Internal.MemorySet(transmitDescriptors, 0, RingSize * 16);

		for (uint i = 0; i < RingSize; i++)
		{
			receiveBuffers[i] = HAL.AllocateDmaMemory(BufferSize, 16).Address;
			transmitBuffers[i] = HAL.AllocateDmaMemory(BufferSize, 16).Address;
			Internal.MemorySet(receiveBuffers[i], 0, BufferSize);
			Internal.MemorySet(transmitBuffers[i], 0, BufferSize);

			var receiveAddress = receiveBuffers[i].ToUInt64();
			receiveDescriptors.Store64(i * 16, receiveAddress);
			transmitDescriptors.Store8(i * 16 + 12, 1);
		}

		receiveIndex = 0;
		transmitIndex = 0;
		discardingReceive = false;

		var receiveAddressLow = (uint)receiveDescriptors.ToUInt64();
		var receiveAddressHigh = (uint)(receiveDescriptors.ToUInt64() >> 32);
		var transmitAddressLow = (uint)transmitDescriptors.ToUInt64();
		var transmitAddressHigh = (uint)(transmitDescriptors.ToUInt64() >> 32);

		registers.Write32(RdBaseLow, receiveAddressLow);
		registers.Write32(RdBaseHigh, receiveAddressHigh);
		registers.Write32(RdLength, RingSize * 16);
		registers.Write32(RdHead, 0);
		registers.Write32(RdTail, RingSize - 1);

		registers.Write32(TdBaseLow, transmitAddressLow);
		registers.Write32(TdBaseHigh, transmitAddressHigh);
		registers.Write32(TdLength, RingSize * 16);
		registers.Write32(TdHead, 0);
		registers.Write32(TdTail, 0);
	}
}
