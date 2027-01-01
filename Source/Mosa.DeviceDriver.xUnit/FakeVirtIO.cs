// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;

namespace Mosa.DeviceDriver.xUnit;

internal sealed class FakeVirtIOMemory : IVirtIOMemory
{
	private readonly byte[] data;
	private readonly uint size;

	public FakeVirtIOMemory(uint size, ulong deviceAddress, uint alignment = 16, bool allocateStorage = true)
	{
		data = allocateStorage ? new byte[size] : null;
		this.size = size;
		DeviceAddress = deviceAddress;
		Alignment = alignment;
	}

	public ulong DeviceAddress { get; }

	public uint Size => size;

	public uint Alignment { get; }

	public bool Disposed { get; private set; }

	public bool ThrowOnceOnDispose { get; set; }

	public int DisposeAttempts { get; private set; }

	public Action<uint, ushort> Write16Observer { get; set; }

	public uint ThrowOnRead16Offset { get; set; } = uint.MaxValue;

	public uint ThrowOnRead32Offset { get; set; } = uint.MaxValue;

	public byte Read8(uint offset) => data[Check(offset, 1)];

	public ushort Read16(uint offset)
	{
		if (offset == ThrowOnRead16Offset)
		{
			ThrowOnRead16Offset = uint.MaxValue;
			throw new InvalidOperationException("Injected 16-bit read failure");
		}
		return (ushort)(Read8(offset) | Read8(offset + 1) << 8);
	}

	public uint Read32(uint offset)
	{
		if (offset == ThrowOnRead32Offset)
		{
			ThrowOnRead32Offset = uint.MaxValue;
			throw new InvalidOperationException("Injected 32-bit read failure");
		}
		return Read16(offset) | (uint)Read16(offset + 2) << 16;
	}

	public ulong Read64(uint offset) => Read32(offset) | (ulong)Read32(offset + 4) << 32;

	public void Write8(uint offset, byte value) => data[Check(offset, 1)] = value;

	public void Write16(uint offset, ushort value)
	{
		Write8(offset, (byte)value);
		Write8(offset + 1, (byte)(value >> 8));
		Write16Observer?.Invoke(offset, value);
	}

	public void Write32(uint offset, uint value)
	{
		Write16(offset, (ushort)value);
		Write16(offset + 2, (ushort)(value >> 16));
	}

	public void Write64(uint offset, ulong value)
	{
		Write32(offset, (uint)value);
		Write32(offset + 4, (uint)(value >> 32));
	}

	public void Clear()
	{
		if (data == null)
			throw new InvalidOperationException("This fake only models address-range metadata");
		Array.Clear(data, 0, data.Length);
	}

	public void Dispose()
	{
		DisposeAttempts++;
		if (ThrowOnceOnDispose)
		{
			ThrowOnceOnDispose = false;
			throw new InvalidOperationException("Injected dispose failure");
		}
		Disposed = true;
	}

	private uint Check(uint offset, uint width)
	{
		if (Disposed)
			throw new ObjectDisposedException(nameof(FakeVirtIOMemory));
		if (data == null)
			throw new InvalidOperationException("This fake only models address-range metadata");
		if (offset > Size || width > Size - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		return offset;
	}
}

internal sealed class FakeVirtIOMemoryAllocator : IVirtIOMemoryAllocator
{
	private ulong nextAddress = 0x100000000;

	public List<FakeVirtIOMemory> Allocations { get; } = new List<FakeVirtIOMemory>();

	public IVirtIOMemory Allocate(uint size, uint alignment)
	{
		var memory = new FakeVirtIOMemory(size, nextAddress, alignment);
		nextAddress += (size + 0xFFF) & ~0xFFFu;
		Allocations.Add(memory);
		return memory;
	}
}

internal sealed class FakeVirtIOMemoryOrdering : IVirtIOMemoryOrdering
{
	public List<string> Operations { get; } = new List<string>();

	public void Release() => Operations.Add("release");

	public void Acquire() => Operations.Add("acquire");

	public void Synchronize(IVirtIOMemory memory, VirtIODmaDirection direction) => Operations.Add($"sync:{direction}:{memory?.DeviceAddress.ToString() ?? "null"}");
}

internal sealed class FakeVirtIOMmioRegisters : IVirtIOMmioRegisters
{
	private readonly uint[] registers = new uint[0x100];
	private readonly byte[] config = new byte[0x1000];

	public FakeVirtIOMmioRegisters()
	{
		registers[VirtIOMmioRegisters.MagicValue / 4] = VirtIOMmioRegisters.Magic;
		registers[VirtIOMmioRegisters.Version / 4] = VirtIOMmioRegisters.ModernVersion;
		registers[VirtIOMmioRegisters.DeviceID / 4] = 2;
		registers[VirtIOMmioRegisters.VendorID / 4] = 0x1AF4;
	}

	public uint Size => 0x2000;

	public List<uint> Writes { get; } = new List<uint>();

	public uint LastConfigWidth { get; private set; }

	public int GenerationReadsBeforeStable { get; set; }

	public int GenerationReadCount { get; private set; }

	public void SetDeviceID(uint value) => registers[VirtIOMmioRegisters.DeviceID / 4] = value;

	public uint GetWrittenValue(uint offset) => registers[offset / 4];

	public uint Read32(uint offset)
	{
		CheckControl(offset);
		if (offset == VirtIOMmioRegisters.DeviceFeatures)
			return registers[VirtIOMmioRegisters.DeviceFeaturesSelect / 4] == 0 ? 0x20u : 1u;
		if (offset == VirtIOMmioRegisters.QueueSizeMax)
			return registers[VirtIOMmioRegisters.QueueSelect / 4] == 0 ? 8u : 0u;
		if (offset == VirtIOMmioRegisters.ConfigGeneration)
		{
			GenerationReadCount++;
			return GenerationReadCount <= GenerationReadsBeforeStable ? (uint)GenerationReadCount : 100u;
		}
		return registers[offset / 4];
	}

	public void Write32(uint offset, uint value)
	{
		CheckControl(offset);
		Writes.Add(offset);
		registers[offset / 4] = value;
		if (offset == VirtIOMmioRegisters.DriverFeatures)
			registers[VirtIOMmioRegisters.DeviceFeatures / 4] = value;
	}

	public byte ReadConfig8(uint offset)
	{
		LastConfigWidth = 1;
		return config[CheckConfig(offset, 1)];
	}

	public ushort ReadConfig16(uint offset)
	{
		LastConfigWidth = 2;
		if ((offset & 1) != 0)
			throw new ArgumentException("Unaligned configuration read", nameof(offset));
		return (ushort)(config[CheckConfig(offset, 2)] | config[offset + 1] << 8);
	}

	public uint ReadConfig32(uint offset)
	{
		LastConfigWidth = 4;
		if ((offset & 3) != 0)
			throw new ArgumentException("Unaligned configuration read", nameof(offset));
		return (uint)(config[CheckConfig(offset, 4)] | config[offset + 1] << 8 | config[offset + 2] << 16 | config[offset + 3] << 24);
	}

	public void WriteConfig8(uint offset, byte value) => config[CheckConfig(offset, 1)] = value;

	public void WriteConfig16(uint offset, ushort value)
	{
		WriteConfig8(offset, (byte)value);
		WriteConfig8(offset + 1, (byte)(value >> 8));
	}

	public void WriteConfig32(uint offset, uint value)
	{
		WriteConfig16(offset, (ushort)value);
		WriteConfig16(offset + 2, (ushort)(value >> 16));
	}

	public void SetConfig(uint offset, byte[] value)
	{
		for (var index = 0; index < value.Length; index++)
			config[offset + (uint)index] = value[index];
	}

	private static void CheckControl(uint offset)
	{
		if (offset >= VirtIOMmioRegisters.Config || (offset & 3) != 0)
			throw new ArgumentOutOfRangeException(nameof(offset));
	}

	private uint CheckConfig(uint offset, uint width)
	{
		if (offset > (uint)config.Length || width > (uint)config.Length - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		return offset;
	}
}
