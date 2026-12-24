// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.PCI;

namespace Mosa.DeviceDriver.xUnit;

internal sealed class FakePciController : IPCIController
{
	private readonly byte[] data = new byte[256];
	private readonly Dictionary<byte, uint> sizingMasks = new Dictionary<byte, uint>();
	private readonly HashSet<byte> sizing = new HashSet<byte>();

	public List<string> Operations { get; } = new List<string>();

	public uint ThrowOnWriteRegister { get; set; } = uint.MaxValue;

	public uint ThrowOnWriteValue { get; set; } = uint.MaxValue;

	public bool ThrowOnlyOnce { get; set; }

	public byte ThrowOnReadRegister { get; set; } = byte.MaxValue;

	public uint ReadConfig32(byte bus, byte slot, byte function, byte register)
		=> throw new NotSupportedException();

	public uint ReadConfig32(PCIDeviceConfiguration configuration, byte register)
	{
		Check(register, 4, 4);
		Operations.Add($"r32:{register:X2}");
		if (sizing.Contains(register))
			return sizingMasks.TryGetValue(register, out var mask) ? mask : 0;
		return data[register] | (uint)data[register + 1] << 8 | (uint)data[register + 2] << 16 | (uint)data[register + 3] << 24;
	}

	public ushort ReadConfig16(PCIDeviceConfiguration configuration, byte register)
	{
		Check(register, 2, 2);
		if (register == ThrowOnReadRegister)
			throw new InvalidOperationException("Injected PCI configuration read failure");
		return (ushort)(data[register] | data[register + 1] << 8);
	}

	public byte ReadConfig8(PCIDeviceConfiguration configuration, byte register) => data[register];

	public void WriteConfig32(PCIDeviceConfiguration configuration, byte register, uint value)
	{
		Check(register, 4, 4);
		Operations.Add($"w32:{register:X2}:{value:X8}");
		ThrowIfRequested(register, value);
		if (value == uint.MaxValue && register >= 0x10 && register <= 0x24 && (register & 3) == 0)
		{
			sizing.Add(register);
			return;
		}
		sizing.Remove(register);
		Set32(register, value);
	}

	public void WriteConfig16(PCIDeviceConfiguration configuration, byte register, ushort value)
	{
		Check(register, 2, 2);
		ThrowIfRequested(register, value);
		data[register] = (byte)value;
		data[register + 1] = (byte)(value >> 8);
	}

	public void WriteConfig8(PCIDeviceConfiguration configuration, byte register, byte value)
	{
		ThrowIfRequested(register, value);
		data[register] = value;
	}

	public void Set8(byte register, byte value) => data[register] = value;

	public void Set16(byte register, ushort value)
	{
		data[register] = (byte)value;
		data[register + 1] = (byte)(value >> 8);
	}

	public void Set32(byte register, uint value)
	{
		Set16(register, (ushort)value);
		Set16((byte)(register + 2), (ushort)(value >> 16));
	}

	public uint Get32(byte register) => data[register] | (uint)data[register + 1] << 8 | (uint)data[register + 2] << 16 | (uint)data[register + 3] << 24;

	public ushort Get16(byte register) => (ushort)(data[register] | data[register + 1] << 8);

	public void SetSizingMask(byte register, uint mask) => sizingMasks[register] = mask;

	private void ThrowIfRequested(byte register, uint value)
	{
		if (register != ThrowOnWriteRegister || value != ThrowOnWriteValue)
			return;
		if (ThrowOnlyOnce)
			ThrowOnWriteRegister = uint.MaxValue;
		throw new InvalidOperationException("Injected PCI controller write failure");
	}

	private static void Check(byte register, uint width, uint alignment)
	{
		if ((register & (alignment - 1)) != 0)
			throw new ArgumentException("Unaligned PCI configuration access", nameof(register));
		if (width > 256u - register)
			throw new ArgumentOutOfRangeException(nameof(register));
	}
}
