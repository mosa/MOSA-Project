// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// CPU access to a DMA region, kept separate from its device-visible address.
/// </summary>
public interface IVirtIOMemory : IDisposable
{
	ulong DeviceAddress { get; }

	uint Size { get; }

	uint Alignment { get; }

	byte Read8(uint offset);

	ushort Read16(uint offset);

	uint Read32(uint offset);

	ulong Read64(uint offset);

	void Write8(uint offset, byte value);

	void Write16(uint offset, ushort value);

	void Write32(uint offset, uint value);

	void Write64(uint offset, ulong value);

	void Clear();
}
