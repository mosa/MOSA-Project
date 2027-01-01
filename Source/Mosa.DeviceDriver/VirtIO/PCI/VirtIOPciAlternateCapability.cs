// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// A single bounded parse of direct structures and alternate PCI-CFG windows.
/// </summary>
internal sealed class VirtIOPciCapabilitySet
{
	public VirtIOPciCapabilitySet(List<VirtIOPciCapability> structures, List<VirtIOPciAlternateCapability> alternateAccess)
	{
		Structures = structures ?? throw new System.ArgumentNullException(nameof(structures));
		AlternateAccess = alternateAccess ?? throw new System.ArgumentNullException(nameof(alternateAccess));
	}

	public List<VirtIOPciCapability> Structures { get; }

	public List<VirtIOPciAlternateCapability> AlternateAccess { get; }
}

/// <summary>
/// Describes the writable window in a VIRTIO_PCI_CAP_PCI_CFG capability.
/// Offset and length in that capability are access settings, not a target range.
/// </summary>
internal sealed class VirtIOPciAlternateCapability
{
	public const uint BarSelectorOffset = 4;
	public const uint OffsetSelectorOffset = 8;
	public const uint LengthSelectorOffset = 12;
	public const uint DataWindowOffset = 16;

	public VirtIOPciAlternateCapability(uint capabilityOffset, string validationError = null)
	{
		CapabilityOffset = capabilityOffset;
		ValidationError = validationError;
	}

	public uint CapabilityOffset { get; }

	public uint DataOffset => CapabilityOffset + DataWindowOffset;

	public string ValidationError { get; }

	public bool IsUsable => ValidationError == null;
}
