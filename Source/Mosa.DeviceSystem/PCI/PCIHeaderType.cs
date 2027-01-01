// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.PCI;

/// <summary>
/// Values in the low seven bits of the PCI header-type register.
/// Bit 7 independently indicates a multifunction device.
/// </summary>
public enum PCIHeaderType : byte
{
	Endpoint = 0,
	PciToPciBridge = 1,
	CardBusBridge = 2
}
