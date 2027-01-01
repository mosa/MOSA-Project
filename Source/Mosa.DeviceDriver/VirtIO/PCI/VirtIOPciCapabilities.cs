// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.PCI;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Bounded parser for VirtIO vendor-specific capabilities in 256-byte conventional PCI configuration space.
/// </summary>
public static class VirtIOPciCapabilities
{
	public const byte VendorCapabilityID = 0x09;
	public const uint ConfigurationSpaceSize = PCICapabilityList.ConfigurationSpaceSize;
	public const uint MaximumCapabilityCount = PCICapabilityList.MaximumTraversalCount;
	private const uint VendorCapabilityHeaderLength = PCICapabilityList.HeaderSize;
	private const uint VendorCapabilityLengthOffset = 2;
	private const uint VendorCapabilityTypeOffset = 3;
	private const uint VendorCapabilityBarOffset = 4;
	private const uint VendorCapabilityIdOffset = 5;
	private const uint VendorCapabilityStructureOffset = 8;
	private const uint VendorCapabilityStructureLengthOffset = 12;
	private const uint VendorCapabilityExtensionOffset = 16;
	private const uint VendorCapabilityHighExtensionOffset = 20;
	private const uint BaseCapabilityLength = 16;
	private const uint NotifyCapabilityLength = 20;
	private const uint AlternateCapabilityLength = 20;
	private const uint Capability64Length = 24;

	public static IReadOnlyList<VirtIOPciCapability> Parse(IVirtIOPciConfigurationSpace configuration, IReadOnlyList<VirtIOPciBar> bars, uint status) => ParseSet(configuration, bars, status).Structures;

	/// <summary>
	/// Parses direct structures and alternate access windows in one bounded traversal.
	/// Alternate selector fields are never interpreted as static structure ranges.
	/// </summary>
	internal static VirtIOPciCapabilitySet ParseSet(IVirtIOPciConfigurationSpace configuration, IReadOnlyList<VirtIOPciBar> bars, uint status)
	{
		if (configuration == null)
			throw new ArgumentNullException(nameof(configuration));
		if (bars == null)
			throw new ArgumentNullException(nameof(bars));
		if (bars.Count < 6)
			throw new ArgumentException("Six conventional PCI BAR slots are required", nameof(bars));
		if ((status & (ushort)PCIStatus.Capability) == 0)
			return new VirtIOPciCapabilitySet(new List<VirtIOPciCapability>(), new List<VirtIOPciAlternateCapability>());

		var capabilities = new List<VirtIOPciCapability>();
		var alternateCapabilities = new List<VirtIOPciAlternateCapability>();
		var visited = new bool[ConfigurationSpaceSize / PCICapabilityList.PointerAlignment];
		uint offset = configuration.Read8(PCIConfigurationHeader.CapabilitiesPointer);
		for (var count = 0; count < MaximumCapabilityCount && offset != 0; count++)
		{
			if ((offset & (PCICapabilityList.PointerAlignment - 1)) != 0 || offset < PCICapabilityList.FirstStandardCapabilityOffset || offset > ConfigurationSpaceSize - PCICapabilityList.MinimumEntrySize)
				throw new InvalidOperationException("PCI capability lies outside conventional configuration space");
			if (visited[offset / PCICapabilityList.PointerAlignment])
				throw new InvalidOperationException("PCI capability list contains a cycle");
			visited[offset / PCICapabilityList.PointerAlignment] = true;
			var capabilityID = configuration.Read8(offset + PCICapabilityList.EntryIdentifierOffset);
			uint next = configuration.Read8(offset + PCICapabilityList.NextPointerOffset);
			if (capabilityID != VendorCapabilityID)
			{
				offset = next;
				continue;
			}

			uint length = configuration.Read8(offset + VendorCapabilityLengthOffset);
			if (length < VendorCapabilityHeaderLength || offset > ConfigurationSpaceSize - length)
				throw new InvalidOperationException("Invalid PCI vendor capability length");
			var rawType = configuration.Read8(offset + VendorCapabilityTypeOffset);
			var type = GetCapabilityType(rawType);
			if (type == null || type.Value == VirtIOPciCapabilityType.Vendor)
			{
				offset = next;
				continue;
			}
			if (type.Value == VirtIOPciCapabilityType.PciConfiguration)
			{
				alternateCapabilities.Add(new VirtIOPciAlternateCapability(offset, length < AlternateCapabilityLength ? "Alternate PCI-CFG capability must be at least 20 bytes" : null));
				offset = next;
				continue;
			}
			if (length <= VendorCapabilityBarOffset)
			{
				capabilities.Add(new VirtIOPciCapability(type.Value, offset, 0, 0, 0, 0, 0, false, "VirtIO PCI capability is shorter than its required layout"));
				offset = next;
				continue;
			}
			var barIndex = configuration.Read8(offset + VendorCapabilityBarOffset);
			if (barIndex >= 6)
			{
				offset = next;
				continue;
			}

			var requiredLength = type.Value == VirtIOPciCapabilityType.Notify ? NotifyCapabilityLength :
				type.Value == VirtIOPciCapabilityType.SharedMemory ? Capability64Length : BaseCapabilityLength;
			if (length < requiredLength)
			{
				var id = length > VendorCapabilityIdOffset ? configuration.Read8(offset + VendorCapabilityIdOffset) : (byte)0;
				capabilities.Add(new VirtIOPciCapability(type.Value, offset, barIndex, id, 0, 0, 0, false, "VirtIO PCI capability is shorter than its required layout"));
				offset = next;
				continue;
			}

			ulong capabilityOffset = configuration.Read32(offset + VendorCapabilityStructureOffset);
			ulong capabilityLength = configuration.Read32(offset + VendorCapabilityStructureLengthOffset);
			uint multiplier = 0;
			var hasMultiplier = false;
			if (type.Value == VirtIOPciCapabilityType.Notify)
			{
				multiplier = configuration.Read32(offset + VendorCapabilityExtensionOffset);
				hasMultiplier = true;
			}
			else if (type.Value == VirtIOPciCapabilityType.SharedMemory)
			{
				capabilityOffset |= (ulong)configuration.Read32(offset + VendorCapabilityExtensionOffset) << 32;
				capabilityLength |= (ulong)configuration.Read32(offset + VendorCapabilityHighExtensionOffset) << 32;
			}

			var bar = bars[barIndex];
			string validationError = null;
			if (bar == null || bar.IsUpper)
				validationError = "VirtIO PCI capability references an unavailable BAR";
			else if (!bar.IsAssigned)
				validationError = "VirtIO PCI capability references an unassigned BAR";
			else if (capabilityLength == 0 || capabilityOffset > bar.Size || capabilityLength > bar.Size - capabilityOffset)
				validationError = "VirtIO PCI capability structure lies outside its BAR";
			capabilities.Add(new VirtIOPciCapability(type.Value, offset, barIndex, configuration.Read8(offset + VendorCapabilityIdOffset), capabilityOffset, capabilityLength, multiplier, hasMultiplier, validationError));
			offset = next;
		}

		if (offset != 0)
			throw new InvalidOperationException("PCI capability list exceeds the traversal bound");
		return new VirtIOPciCapabilitySet(capabilities, alternateCapabilities);
	}

	public static VirtIOPciCapability FindFirst(IReadOnlyList<VirtIOPciCapability> capabilities, IReadOnlyList<VirtIOPciBar> bars, VirtIOPciCapabilityType type, ulong minimumLength = 0, ulong alignment = 1, byte id = 0) => FindFirst(capabilities, bars, type, false, minimumLength, alignment, id);

	internal static VirtIOPciCapability FindFirst(IReadOnlyList<VirtIOPciCapability> capabilities, IReadOnlyList<VirtIOPciBar> bars, VirtIOPciCapabilityType type, bool allowIO, ulong minimumLength = 0, ulong alignment = 1, byte id = 0)
	{
		if (capabilities == null)
			throw new ArgumentNullException(nameof(capabilities));
		if (bars == null)
			throw new ArgumentNullException(nameof(bars));
		if (alignment == 0 || (alignment & (alignment - 1)) != 0)
			throw new ArgumentOutOfRangeException(nameof(alignment));
		for (var index = 0; index < capabilities.Count; index++)
		{
			var capability = capabilities[index];
			if (capability.Type != type || !capability.IsUsable || capability.Length < minimumLength || (capability.Offset & (alignment - 1)) != 0)
				continue;
			if (type == VirtIOPciCapabilityType.SharedMemory && capability.Id != id)
				continue;
			if (capability.BarIndex >= bars.Count)
				continue;
			var bar = bars[capability.BarIndex];
			if (bar == null || !bar.IsAssigned || (!allowIO && bar.Kind == VirtIOPciBarKind.IO))
				continue;
			return capability;
		}
		return null;
	}

	private static VirtIOPciCapabilityType? GetCapabilityType(byte value)
	{
		switch (value)
		{
			case (byte)VirtIOPciCapabilityType.Common: return VirtIOPciCapabilityType.Common;
			case (byte)VirtIOPciCapabilityType.Notify: return VirtIOPciCapabilityType.Notify;
			case (byte)VirtIOPciCapabilityType.ISR: return VirtIOPciCapabilityType.ISR;
			case (byte)VirtIOPciCapabilityType.Device: return VirtIOPciCapabilityType.Device;
			case (byte)VirtIOPciCapabilityType.PciConfiguration: return VirtIOPciCapabilityType.PciConfiguration;
			case (byte)VirtIOPciCapabilityType.SharedMemory: return VirtIOPciCapabilityType.SharedMemory;
			case (byte)VirtIOPciCapabilityType.Vendor: return VirtIOPciCapabilityType.Vendor;
			default: return null;
		}
	}
}
