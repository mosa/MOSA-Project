// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;

namespace Mosa.DeviceDriver.xUnit;

internal sealed class FaultInjectingVirtIOMemory : IVirtIOMemory
{
	private readonly IVirtIOMemory inner;

	public FaultInjectingVirtIOMemory(IVirtIOMemory inner) => this.inner = inner;

	public ulong DeviceAddress => inner.DeviceAddress;

	public uint Size => inner.Size;

	public uint Alignment => inner.Alignment;

	public uint ThrowAfterWriteOffset { get; set; } = uint.MaxValue;

	public uint ThrowBeforeWriteOffset { get; set; } = uint.MaxValue;

	public byte Read8(uint offset) => inner.Read8(offset);

	public ushort Read16(uint offset) => inner.Read16(offset);

	public uint Read32(uint offset) => inner.Read32(offset);

	public ulong Read64(uint offset) => inner.Read64(offset);

	public void Write8(uint offset, byte value)
	{
		ThrowBeforeWrite(offset);
		inner.Write8(offset, value);
		ThrowIfArmed(offset);
	}

	public void Write16(uint offset, ushort value)
	{
		ThrowBeforeWrite(offset);
		inner.Write16(offset, value);
		ThrowIfArmed(offset);
	}

	public void Write32(uint offset, uint value)
	{
		ThrowBeforeWrite(offset);
		inner.Write32(offset, value);
		ThrowIfArmed(offset);
	}

	public void Write64(uint offset, ulong value)
	{
		ThrowBeforeWrite(offset);
		inner.Write64(offset, value);
		ThrowIfArmed(offset);
	}

	public void Clear() => inner.Clear();

	public void Dispose() => inner.Dispose();

	private void ThrowBeforeWrite(uint offset)
	{
		if (offset != ThrowBeforeWriteOffset)
			return;
		ThrowBeforeWriteOffset = uint.MaxValue;
		throw new InvalidOperationException("Injected pre-write failure");
	}

	private void ThrowIfArmed(uint offset)
	{
		if (offset != ThrowAfterWriteOffset)
			return;
		ThrowAfterWriteOffset = uint.MaxValue;
		throw new InvalidOperationException("Injected post-write failure");
	}
}
