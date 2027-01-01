// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.PCI;

/// <summary>
/// Conventional PCI capability-list layout and traversal policy.
/// </summary>
public struct PCICapabilityList
{
	public const int EntryIdentifierOffset = 0;
	public const int NextPointerOffset = 1;
	public const int MinimumEntrySize = 4;
	public const int PointerAlignment = 4;
	public const int HeaderSize = MinimumEntrySize;

	/// <summary>
	/// Conventional configuration space is 256 bytes; the last aligned pointer
	/// that can address a four-byte capability header is therefore 0xFC.
	/// </summary>
	public const int ConfigurationSpaceSize = 0x100;
	public const int LastCapabilityOffset = ConfigurationSpaceSize - MinimumEntrySize;

	/// <summary>
	/// The endpoint/PCI-to-PCI bridge header reserves bytes below 0x40 for
	/// standard registers. This is a layout bound, not a capability count.
	/// </summary>
	public const int FirstStandardCapabilityOffset = 0x40;

	/// <summary>
	/// Defensive driver limit for cyclic or otherwise malformed lists.
	/// The aligned conventional space has 48 possible capability slots from
	/// 0x40 through 0xFC; CardBus has fewer because its first slot is 0x80.
	/// </summary>
	public const int MaximumTraversalCount = 48;
}
