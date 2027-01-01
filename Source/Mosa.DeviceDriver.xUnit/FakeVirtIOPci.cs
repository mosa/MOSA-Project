// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO.PCI;

namespace Mosa.DeviceDriver.xUnit;

internal sealed class FakeVirtIOPciConfigurationSpace : IVirtIOPciConfigurationSpace
{
	private readonly byte[] data = new byte[256];
	private readonly Dictionary<uint, uint> sizingMasks = new Dictionary<uint, uint>();
	private readonly HashSet<uint> sizing = new HashSet<uint>();

	public List<string> Operations { get; } = new List<string>();

	public uint ThrowOnWriteOffset { get; set; } = uint.MaxValue;

	public uint ThrowOnWriteValue { get; set; } = uint.MaxValue;

	public bool ThrowOnlyOnceOnWrite { get; set; }

	public byte Read8(uint offset)
	{
		Check(offset, 1, 1);
		Operations.Add($"r8:{offset}");
		return data[offset];
	}

	public ushort Read16(uint offset)
	{
		Check(offset, 2, 2);
		Operations.Add($"r16:{offset}");
		return (ushort)(data[offset] | data[offset + 1] << 8);
	}

	public uint Read32(uint offset)
	{
		Check(offset, 4, 4);
		Operations.Add($"r32:{offset}");
		if (sizing.Contains(offset))
			return sizingMasks.TryGetValue(offset, out var mask) ? mask : 0;
		return data[offset] | (uint)data[offset + 1] << 8 | (uint)data[offset + 2] << 16 | (uint)data[offset + 3] << 24;
	}

	public void Write8(uint offset, byte value)
	{
		Check(offset, 1, 1);
		Operations.Add($"w8:{offset}:{value}");
		data[offset] = value;
	}

	public void Write16(uint offset, ushort value)
	{
		Check(offset, 2, 2);
		Operations.Add($"w16:{offset}:{value}");
		if (offset == ThrowOnWriteOffset && value == ThrowOnWriteValue)
		{
			if (ThrowOnlyOnceOnWrite)
				ThrowOnWriteOffset = uint.MaxValue;
			throw new InvalidOperationException("Injected PCI configuration write failure");
		}
		data[offset] = (byte)value;
		data[offset + 1] = (byte)(value >> 8);
	}

	public void Write32(uint offset, uint value)
	{
		Check(offset, 4, 4);
		Operations.Add($"w32:{offset}:{value:X8}");
		if (offset == ThrowOnWriteOffset && value == ThrowOnWriteValue)
		{
			if (ThrowOnlyOnceOnWrite)
				ThrowOnWriteOffset = uint.MaxValue;
			throw new InvalidOperationException("Injected PCI configuration write failure");
		}
		if (value == uint.MaxValue && offset >= 0x10 && offset <= 0x24 && (offset & 3) == 0)
		{
			sizing.Add(offset);
			return;
		}
		sizing.Remove(offset);
		data[offset] = (byte)value;
		data[offset + 1] = (byte)(value >> 8);
		data[offset + 2] = (byte)(value >> 16);
		data[offset + 3] = (byte)(value >> 24);
	}

	public byte Get8(uint offset) => data[offset];

	public void Set8(uint offset, byte value) => data[offset] = value;

	public void Set16(uint offset, ushort value)
	{
		Set8(offset, (byte)value);
		Set8(offset + 1, (byte)(value >> 8));
	}

	public void Set32(uint offset, uint value)
	{
		Set16(offset, (ushort)value);
		Set16(offset + 2, (ushort)(value >> 16));
	}

	public uint Get32(uint offset) => Read8(offset) | (uint)Read8(offset + 1) << 8 | (uint)Read8(offset + 2) << 16 | (uint)Read8(offset + 3) << 24;

	public uint Peek32(uint offset) => data[offset] | (uint)data[offset + 1] << 8 | (uint)data[offset + 2] << 16 | (uint)data[offset + 3] << 24;

	public void SetSizingMask(uint offset, uint mask) => sizingMasks[offset] = mask;

	public void AddCapability(uint offset, byte next, byte length, byte type, byte bar, byte id, uint structureOffset, uint structureLength, uint extension = 0, uint extensionHigh = 0)
	{
		Set8(offset, VirtIOPciCapabilities.VendorCapabilityID);
		Set8(offset + 1, next);
		Set8(offset + 2, length);
		Set8(offset + 3, type);
		Set8(offset + 4, bar);
		Set8(offset + 5, id);
		Set32(offset + 8, structureOffset);
		Set32(offset + 12, structureLength);
		if (length >= 20 && (type == 2 || type == 5 || type == 8))
			Set32(offset + 16, extension);
		if (length >= 24 && type == 8)
			Set32(offset + 20, extensionHigh);
	}

	private void Check(uint offset, uint width, uint alignment)
	{
		if ((offset & (alignment - 1)) != 0)
			throw new ArgumentException("Unaligned PCI configuration access", nameof(offset));
		if (offset > 256 || width > 256 - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
	}
}

internal sealed class FakeVirtIOPciRegisterRegion : IVirtIOPciRegisterRegion
{
	private readonly byte[] data;

	public FakeVirtIOPciRegisterRegion(ulong size)
	{
		if (size > int.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(size));
		data = new byte[(int)size];
		Size = size;
	}

	public ulong Size { get; }

	public List<string> Operations { get; } = new List<string>();

	public int IsrReads { get; private set; }

	public uint IsrOffset { get; set; } = uint.MaxValue;

	public byte Read8(ulong offset)
	{
		var index = Check(offset, 1, 1);
		Operations.Add($"r8:{offset}");
		var value = data[index];
		if (offset == IsrOffset)
		{
			IsrReads++;
			data[index] = 0;
		}
		return value;
	}

	public ushort Read16(ulong offset)
	{
		var index = Check(offset, 2, 2);
		Operations.Add($"r16:{offset}");
		return (ushort)(data[index] | data[index + 1] << 8);
	}

	public uint Read32(ulong offset)
	{
		var index = Check(offset, 4, 4);
		Operations.Add($"r32:{offset}");
		return data[index] | (uint)data[index + 1] << 8 | (uint)data[index + 2] << 16 | (uint)data[index + 3] << 24;
	}

	public void Write8(ulong offset, byte value)
	{
		var index = Check(offset, 1, 1);
		Operations.Add($"w8:{offset}:{value}");
		data[index] = value;
	}

	public void Write16(ulong offset, ushort value)
	{
		var index = Check(offset, 2, 2);
		Operations.Add($"w16:{offset}:{value}");
		data[index] = (byte)value;
		data[index + 1] = (byte)(value >> 8);
	}

	public void Write32(ulong offset, uint value)
	{
		var index = Check(offset, 4, 4);
		Operations.Add($"w32:{offset}:{value:X8}");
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

	private int Check(ulong offset, ulong width, ulong alignment)
	{
		if ((offset & (alignment - 1)) != 0)
			throw new ArgumentException("Unaligned register access", nameof(offset));
		if (offset > Size || width > Size - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		return (int)offset;
	}
}
