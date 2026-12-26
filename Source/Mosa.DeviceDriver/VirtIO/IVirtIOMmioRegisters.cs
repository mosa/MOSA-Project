// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// aligned 32-bit register access and natural-width device configuration access.
/// </summary>
public interface IVirtIOMmioRegisters
{
	uint Size { get; }

	uint Read32(uint offset);

	void Write32(uint offset, uint value);

	byte ReadConfig8(uint offset);

	ushort ReadConfig16(uint offset);

	uint ReadConfig32(uint offset);

	void WriteConfig8(uint offset, byte value);

	void WriteConfig16(uint offset, ushort value);

	void WriteConfig32(uint offset, uint value);
}
