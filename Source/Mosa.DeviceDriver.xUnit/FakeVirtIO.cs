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

	public byte Read8(uint offset) => data[Check(offset, 1)];

	public ushort Read16(uint offset) => (ushort)(Read8(offset) | Read8(offset + 1) << 8);

	public uint Read32(uint offset) => Read16(offset) | (uint)Read16(offset + 2) << 16;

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


