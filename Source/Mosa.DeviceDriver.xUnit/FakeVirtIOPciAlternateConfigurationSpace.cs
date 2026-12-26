// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO.PCI;

namespace Mosa.DeviceDriver.xUnit;

/// <summary>
/// Models only the alternate-window device side effects. This is not a DMA/MMIO model.
/// </summary>
internal sealed class FakeVirtIOPciAlternateConfigurationSpace : IVirtIOPciConfigurationSpace
{
	private readonly FakeVirtIOPciConfigurationSpace configuration = new FakeVirtIOPciConfigurationSpace();
	private readonly Dictionary<byte, IVirtIOPciRegisterRegion> bars = new Dictionary<byte, IVirtIOPciRegisterRegion>();

	public FakeVirtIOPciAlternateConfigurationSpace(uint dataOffset)
	{
		DataOffset = dataOffset;
	}

	public uint DataOffset { get; }

	public List<string> Operations => configuration.Operations;

	public uint ThrowOnWriteOffset { get => configuration.ThrowOnWriteOffset; set => configuration.ThrowOnWriteOffset = value; }

	public uint ThrowOnWriteValue { get => configuration.ThrowOnWriteValue; set => configuration.ThrowOnWriteValue = value; }

	public uint ThrowOnReadOffset { get; set; } = uint.MaxValue;

	public uint RejectedSelectorOffset { get; set; } = uint.MaxValue;

	public byte Read8(uint offset)
	{
		if (offset == DataOffset)
		{
			Operations.Add($"r8:{offset}");
			return (byte)ReadWindow(1);
		}
		if (offset == ThrowOnReadOffset)
			throw new InvalidOperationException("Injected PCI configuration read failure");
		return configuration.Read8(offset);
	}

	public ushort Read16(uint offset)
	{
		if (offset == DataOffset)
		{
			Operations.Add($"r16:{offset}");
			return (ushort)ReadWindow(2);
		}
		return configuration.Read16(offset);
	}

	public uint Read32(uint offset)
	{
		if (offset == DataOffset)
		{
			Operations.Add($"r32:{offset}");
			return (uint)ReadWindow(4);
		}
		if (offset == ThrowOnReadOffset)
			throw new InvalidOperationException("Injected PCI configuration read failure");
		return configuration.Read32(offset);
	}

	public void Write8(uint offset, byte value)
	{
		if (offset == DataOffset)
		{
			Operations.Add($"w8:{offset}:{value}");
			WriteWindow(1, value);
			return;
		}
		configuration.Write8(offset, value);
	}

	public void Write16(uint offset, ushort value)
	{
		if (offset == DataOffset)
		{
			Operations.Add($"w16:{offset}:{value}");
			WriteWindow(2, value);
			return;
		}
		configuration.Write16(offset, value);
	}

	public void Write32(uint offset, uint value)
	{
		if (offset == DataOffset)
		{
			Operations.Add($"w32:{offset}:{value:X8}");
			WriteWindow(4, value);
			return;
		}
		configuration.Write32(offset, value);
		if (offset == RejectedSelectorOffset)
			configuration.Set32(offset, value + 1);
	}

	public void Set8(uint offset, byte value) => configuration.Set8(offset, value);

	public void Set16(uint offset, ushort value) => configuration.Set16(offset, value);

	public void Set32(uint offset, uint value) => configuration.Set32(offset, value);

	public uint Get32(uint offset) => configuration.Get32(offset);

	public void AddCapability(uint offset, byte next, byte length, byte type, byte bar, byte id, uint structureOffset, uint structureLength, uint extension = 0, uint extensionHigh = 0) => configuration.AddCapability(offset, next, length, type, bar, id, structureOffset, structureLength, extension, extensionHigh);

	public void AddAlternate(uint offset, byte next, byte length) => AddCapability(offset, next, length, 5, 0, 0, 0, 0);

	public void AddBar(byte index, IVirtIOPciRegisterRegion region) => bars[index] = region;

	private ulong ReadWindow(uint width)
	{
		if (DataOffset == ThrowOnReadOffset)
			throw new InvalidOperationException("Injected alternate data-window read failure");
		var bar = GetSelectedBar(out var targetOffset, out var accessWidth);
		Operations.Add($"window-r{accessWidth}:{targetOffset}");
		if (accessWidth != width)
			throw new InvalidOperationException("Data-window width does not match its selector");
		switch (width)
		{
			case 1: return bar.Read8(targetOffset);
			case 2: return bar.Read16(targetOffset);
			case 4: return bar.Read32(targetOffset);
			default: throw new InvalidOperationException("Invalid alternate data-window width");
		}
	}

	private void WriteWindow(uint width, ulong value)
	{
		var bar = GetSelectedBar(out var targetOffset, out var accessWidth);
		Operations.Add($"window-w{accessWidth}:{targetOffset}");
		if (accessWidth != width)
			throw new InvalidOperationException("Data-window width does not match its selector");
		switch (width)
		{
			case 1: bar.Write8(targetOffset, (byte)value); break;
			case 2: bar.Write16(targetOffset, (ushort)value); break;
			case 4: bar.Write32(targetOffset, (uint)value); break;
			default: throw new InvalidOperationException("Invalid alternate data-window width");
		}
	}

	private IVirtIOPciRegisterRegion GetSelectedBar(out uint targetOffset, out uint accessWidth)
	{
		var capabilityOffset = DataOffset - 16;
		if (!bars.TryGetValue(configuration.Get8(capabilityOffset + 4), out var bar))
			throw new InvalidOperationException("Alternate window references an unknown BAR");
		targetOffset = configuration.Peek32(capabilityOffset + 8);
		accessWidth = configuration.Peek32(capabilityOffset + 12);
		return bar;
	}
}
