// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO.PCI;

public enum VirtIOPciCapabilityType : byte
{
	Common = 1,
	Notify = 2,
	ISR = 3,
	Device = 4,
	PciConfiguration = 5,
	SharedMemory = 8,
	Vendor = 9
}

/// <summary>
/// A validated-layout description of a VirtIO vendor-specific PCI capability.
/// </summary>
public sealed class VirtIOPciCapability
{
	public VirtIOPciCapabilityType Type { get; }

	public uint CapabilityOffset { get; }

	public byte BarIndex { get; }

	public byte Id { get; }

	public ulong Offset { get; }

	public ulong Length { get; }

	public uint NotifyMultiplier { get; }

	public bool HasNotifyMultiplier { get; }

	public string ValidationError { get; }

	public bool IsUsable => ValidationError == null;

	internal VirtIOPciCapability(VirtIOPciCapabilityType type, uint capabilityOffset, byte barIndex, byte id, ulong offset, ulong length, uint notifyMultiplier, bool hasNotifyMultiplier, string validationError = null)
	{
		Type = type;
		CapabilityOffset = capabilityOffset;
		BarIndex = barIndex;
		Id = id;
		Offset = offset;
		Length = length;
		NotifyMultiplier = notifyMultiplier;
		HasNotifyMultiplier = hasNotifyMultiplier;
		ValidationError = validationError;
	}
}
