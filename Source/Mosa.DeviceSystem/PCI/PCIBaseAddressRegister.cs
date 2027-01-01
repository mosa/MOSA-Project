// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.PCI;

/// <summary>
/// Bit fields in a 32-bit PCI base-address register.
/// </summary>
public struct PCIBaseAddressRegister
{
	public const uint AddressSpaceMask = 0x01;
	public const uint IOAddressSpace = 0x01;
	public const uint MemoryAddressSpace = 0x00;
	public const uint MemoryTypeMask = 0x06;
	public const uint MemoryType32 = 0x00;
	public const uint MemoryTypeBelow1MiB = 0x02;
	public const uint MemoryType64 = 0x04;
	public const uint PrefetchableMask = 0x08;
	public const uint IOAddressMask = 0xFFFFFFFCu;
	public const uint MemoryAddressMask = 0xFFFFFFF0u;
}
