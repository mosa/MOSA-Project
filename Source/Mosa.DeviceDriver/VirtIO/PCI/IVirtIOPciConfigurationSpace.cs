// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Natural-width access to conventional PCI configuration space.
/// </summary>
public interface IVirtIOPciConfigurationSpace
{
	byte Read8(uint offset);

	ushort Read16(uint offset);

	uint Read32(uint offset);

	void Write8(uint offset, byte value);

	void Write16(uint offset, ushort value);

	void Write32(uint offset, uint value);
}
