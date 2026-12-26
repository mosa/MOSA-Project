// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.PCI;

namespace Mosa.DeviceDriver.xUnit;

internal sealed class FakeVirtIOPciCommonRegion : FakeVirtIOPciRegisterRegionBase
{
	private readonly ushort[] maximumQueueSizes = new ushort[16];
	private readonly ushort[] queueSizes = new ushort[16];
	private readonly ushort[] queueNotifyOffsets = new ushort[16];
	private readonly bool[] queueEnabled = new bool[16];
	private readonly uint[][] queueAddressRegisters = new uint[16][];
	private readonly uint[] deviceFeatures = new uint[2];
	private readonly uint[] driverFeatures = new uint[2];
	private ushort selectedQueue;
	private uint deviceFeatureSelect;
	private uint driverFeatureSelect;

	public FakeVirtIOPciCommonRegion(ulong size) : base(size)
	{
		for (var index = 0; index < queueAddressRegisters.Length; index++)
			queueAddressRegisters[index] = new uint[6];
	}

	public List<string> Operations { get; } = new List<string>();

	public bool RejectQueueEnable { get; set; }

	public bool RejectQueueSelection { get; set; }

	public bool ThrowOnNumQueuesRead { get; set; }

	public ulong ThrowOnWriteOffset { get; set; } = ulong.MaxValue;

	public bool ThrowOnStatusWrite { get; set; }

	public bool DelayResetCompletion { get; set; }

	public void CompleteReset() => ResetDevice();

	public void SetQueue(ushort index, ushort size, ushort notifyOffset)
	{
		maximumQueueSizes[index] = size;
		queueSizes[index] = size;
		queueNotifyOffsets[index] = notifyOffset;
	}

	public void ResetDevice()
	{
		Set8(VirtIOPciCommonRegisters.DeviceStatus, 0);
		Set16(VirtIOPciCommonRegisters.ConfigMsixVector, 0);
		selectedQueue = 0;
		Array.Clear(queueEnabled, 0, queueEnabled.Length);
		for (var index = 0; index < queueSizes.Length; index++)
		{
			queueSizes[index] = maximumQueueSizes[index];
			Array.Clear(queueAddressRegisters[index], 0, queueAddressRegisters[index].Length);
		}
	}

	public void SetDeviceFeatures(uint selector, uint value) => deviceFeatures[selector] = value;

	public uint GetDriverFeatures(uint selector) => driverFeatures[selector];

	public ushort GetSelectedQueue() => selectedQueue;

	public ushort GetQueueSize(ushort index) => queueSizes[index];

	public ulong GetQueueAddress(ushort index, uint lowRegister)
	{
		var register = GetAddressRegister(lowRegister);
		return queueAddressRegisters[index][register] | (ulong)queueAddressRegisters[index][register + 1] << 32;
	}

	public override byte Read8(ulong offset)
	{
		Operations.Add($"r8:{offset}");
		return base.Read8(offset);
	}

	public override ushort Read16(ulong offset)
	{
		Operations.Add($"r16:{offset}");
		switch (offset)
		{
			case VirtIOPciCommonRegisters.NumQueues:
				if (ThrowOnNumQueuesRead)
					throw new InvalidOperationException("Injected NumQueues read failure");
				return 4;
			case VirtIOPciCommonRegisters.QueueSelect: return selectedQueue;
			case VirtIOPciCommonRegisters.QueueSize: return queueSizes[selectedQueue];
			case VirtIOPciCommonRegisters.QueueEnable: return queueEnabled[selectedQueue] ? (ushort)1 : (ushort)0;
			case VirtIOPciCommonRegisters.QueueNotifyOffset: return queueNotifyOffsets[selectedQueue];
			default: return base.Read16(offset);
		}
	}

	public override uint Read32(ulong offset)
	{
		Operations.Add($"r32:{offset}");
		if (offset == VirtIOPciCommonRegisters.DeviceFeature)
			return deviceFeatureSelect < 2 ? deviceFeatures[deviceFeatureSelect] : 0;
		if (offset == VirtIOPciCommonRegisters.DriverFeature)
			return driverFeatureSelect < 2 ? driverFeatures[driverFeatureSelect] : 0;
		if (IsAddressRegister(offset))
			return queueAddressRegisters[selectedQueue][GetAddressRegister(offset)];
		return base.Read32(offset);
	}

	public override void Write8(ulong offset, byte value)
	{
		Operations.Add($"w8:{offset}:{value}");
		if (offset == VirtIOPciCommonRegisters.DeviceStatus && ThrowOnStatusWrite)
			throw new InvalidOperationException("Injected device status write failure");
		if (offset == VirtIOPciCommonRegisters.DeviceStatus && value == 0)
		{
			Set8(offset, DelayResetCompletion ? (byte)1 : (byte)0);
			if (!DelayResetCompletion)
				ResetDevice();
			return;
		}
		base.Write8(offset, value);
	}

	public override void Write16(ulong offset, ushort value)
	{
		Operations.Add($"w16:{offset}:{value}");
		switch (offset)
		{
			case VirtIOPciCommonRegisters.QueueSelect:
				if (!RejectQueueSelection)
					selectedQueue = value;
				return;
			case VirtIOPciCommonRegisters.QueueSize:
				if (value == 0 || value > maximumQueueSizes[selectedQueue] || (value & (value - 1)) != 0)
					return;
				queueSizes[selectedQueue] = value;
				return;
			case VirtIOPciCommonRegisters.QueueEnable:
				if (value == 0)
					throw new InvalidOperationException("The fake rejects forbidden queue_enable=0 writes");
				if (!RejectQueueEnable)
					queueEnabled[selectedQueue] = true;
				return;
			default:
				base.Write16(offset, value);
				return;
		}
	}

	public override void Write32(ulong offset, uint value)
	{
		Operations.Add($"w32:{offset}:{value:X8}");
		if (offset == ThrowOnWriteOffset)
		{
			ThrowOnWriteOffset = ulong.MaxValue;
			throw new InvalidOperationException("Injected queue register write failure");
		}
		switch (offset)
		{
			case VirtIOPciCommonRegisters.DeviceFeatureSelect:
				deviceFeatureSelect = value;
				return;
			case VirtIOPciCommonRegisters.DriverFeatureSelect:
				driverFeatureSelect = value;
				return;
			case VirtIOPciCommonRegisters.DriverFeature:
				if (driverFeatureSelect < 2)
					driverFeatures[driverFeatureSelect] = value;
				return;
			case VirtIOPciCommonRegisters.QueueDescriptorLow:
			case VirtIOPciCommonRegisters.QueueDescriptorHigh:
			case VirtIOPciCommonRegisters.QueueDriverLow:
			case VirtIOPciCommonRegisters.QueueDriverHigh:
			case VirtIOPciCommonRegisters.QueueDeviceLow:
			case VirtIOPciCommonRegisters.QueueDeviceHigh:
				queueAddressRegisters[selectedQueue][GetAddressRegister(offset)] = value;
				return;
			default:
				base.Write32(offset, value);
				return;
		}
	}

	private static bool IsAddressRegister(ulong offset) => offset >= VirtIOPciCommonRegisters.QueueDescriptorLow && offset <= VirtIOPciCommonRegisters.QueueDeviceHigh;

	private static int GetAddressRegister(ulong offset)
	{
		if (!IsAddressRegister(offset) || ((offset - VirtIOPciCommonRegisters.QueueDescriptorLow) & 3) != 0)
			throw new ArgumentOutOfRangeException(nameof(offset));
		return (int)((offset - VirtIOPciCommonRegisters.QueueDescriptorLow) / 4);
	}
}

internal abstract class FakeVirtIOPciRegisterRegionBase : IVirtIOPciRegisterRegion
{
	private readonly byte[] data;

	protected FakeVirtIOPciRegisterRegionBase(ulong size)
	{
		if (size > int.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(size));
		data = new byte[(int)size];
		Size = size;
	}

	public ulong Size { get; }

	public virtual byte Read8(ulong offset) => data[Check(offset, 1, 1)];

	public virtual ushort Read16(ulong offset)
	{
		var index = Check(offset, 2, 2);
		return (ushort)(data[index] | data[index + 1] << 8);
	}

	public virtual uint Read32(ulong offset)
	{
		var index = Check(offset, 4, 4);
		return data[index] | (uint)data[index + 1] << 8 | (uint)data[index + 2] << 16 | (uint)data[index + 3] << 24;
	}

	public virtual void Write8(ulong offset, byte value) => data[Check(offset, 1, 1)] = value;

	public virtual void Write16(ulong offset, ushort value)
	{
		var index = Check(offset, 2, 2);
		data[index] = (byte)value;
		data[index + 1] = (byte)(value >> 8);
	}

	public virtual void Write32(ulong offset, uint value)
	{
		var index = Check(offset, 4, 4);
		data[index] = (byte)value;
		data[index + 1] = (byte)(value >> 8);
		data[index + 2] = (byte)(value >> 16);
		data[index + 3] = (byte)(value >> 24);
	}

	public void Set8(ulong offset, byte value) => data[Check(offset, 1, 1)] = value;

	public void Set16(ulong offset, ushort value)
	{
		Set8(offset, (byte)value);
		Set8(offset + 1, (byte)(value >> 8));
	}

	public void Set32(ulong offset, uint value)
	{
		Set16(offset, (ushort)value);
		Set16(offset + 2, (ushort)(value >> 16));
	}

	protected int Check(ulong offset, ulong width, ulong alignment)
	{
		if ((offset & (alignment - 1)) != 0)
			throw new ArgumentException("Unaligned register access", nameof(offset));
		if (offset > Size || width > Size - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		return (int)offset;
	}
}

internal sealed class FakeVirtIOPciRegionMapper : IVirtIOPciRegionMapper
{
	private readonly Dictionary<VirtIOPciCapabilityType, IVirtIOPciRegisterRegion> regions = new Dictionary<VirtIOPciCapabilityType, IVirtIOPciRegisterRegion>();

	public FakeVirtIOPciMappingSession Session { get; private set; }

	public int MapCalls { get; private set; }

	public void Add(VirtIOPciCapabilityType type, IVirtIOPciRegisterRegion region) => regions[type] = region;

	public IVirtIOPciMappingSession Map(IReadOnlyList<VirtIOPciBar> bars, VirtIOPciCapability common, VirtIOPciCapability notify, VirtIOPciCapability isr, VirtIOPciCapability device)
	{
		MapCalls++;
		Session = new FakeVirtIOPciMappingSession(
			Get(common), Get(notify), Get(isr), device == null ? null : Get(device));
		return Session;
	}

	private IVirtIOPciRegisterRegion Get(VirtIOPciCapability capability) => regions.TryGetValue(capability.Type, out var region) ? region : null;
}

internal sealed class FakeVirtIOPciMappingSession : IVirtIOPciMappingSession
{
	public FakeVirtIOPciMappingSession(IVirtIOPciRegisterRegion common, IVirtIOPciRegisterRegion notify, IVirtIOPciRegisterRegion isr, IVirtIOPciRegisterRegion device)
	{
		this.common = common;
		Notify = notify;
		ISR = isr;
		Device = device;
	}

	private readonly IVirtIOPciRegisterRegion common;

	IVirtIOPciRegisterRegion IVirtIOPciMappingSession.Common
	{
		get
		{
			if (ThrowOnCommonGetter)
				throw new InvalidOperationException("Injected mapping getter failure");
			return common;
		}
	}

	public IVirtIOPciRegisterRegion CommonRegion => common;
	public IVirtIOPciRegisterRegion Notify { get; }
	public IVirtIOPciRegisterRegion ISR { get; }
	public IVirtIOPciRegisterRegion Device { get; }
	public int DisposeAttempts { get; private set; }
	public bool Disposed { get; private set; }
	public bool ThrowOnceOnDispose { get; set; }

	public bool ThrowOnCommonGetter { get; set; }

	public void Dispose()
	{
		DisposeAttempts++;
		if (ThrowOnceOnDispose)
		{
			ThrowOnceOnDispose = false;
			throw new InvalidOperationException("Injected mapping release failure");
		}
		Disposed = true;
	}
}
