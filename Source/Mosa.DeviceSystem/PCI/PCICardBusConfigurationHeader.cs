// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.PCI;

/// <summary>
/// Register offsets that are specific to the PCI header-type-2 CardBus layout.
/// These offsets must not be reused from the endpoint or PCI-to-PCI bridge layouts.
/// </summary>
public struct PCICardBusConfigurationHeader
{
	public const byte CapabilitiesPointer = 0x14;
	public const byte SecondaryStatusRegister = 0x16;
	public const byte SubSystemVendorID = 0x40;
	public const byte SubSystemID = 0x42;
	public const byte LegacyModeBaseAddress = 0x44;

	/// <summary>
	/// Bytes 0x48 through 0x7F are reserved by the CardBus header layout.
	/// </summary>
	public const int FirstCapabilityOffset = 0x80;
}
