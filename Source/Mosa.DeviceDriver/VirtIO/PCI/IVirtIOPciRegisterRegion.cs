// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Natural-width access to a BAR-relative register window. Implementations must
/// provide device-register semantics; ordinary cached memory is not sufficient.
/// </summary>
public interface IVirtIOPciRegisterRegion
{
	ulong Size { get; }

	byte Read8(ulong offset);

	ushort Read16(ulong offset);

	uint Read32(ulong offset);

	void Write8(ulong offset, byte value);

	void Write16(ulong offset, ushort value);

	void Write32(ulong offset, uint value);
}
