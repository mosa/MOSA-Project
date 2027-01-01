// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceSystem.Framework.MMIO;

/// <summary>
/// Describes a VirtIO-MMIO device supplied by platform firmware or an explicit test inventory.
/// </summary>
public sealed class MMIODeviceConfiguration : BaseDeviceConfiguration
{
	public ulong PhysicalBase { get; }

	public ulong Size { get; }

	public string InventoryID { get; }

	public string Source { get; }

	public int PlatformDeviceID { get; }

	public InterruptDescriptor? Interrupt { get; }

	public bool Polling { get; }

	public MMIODeviceConfiguration(ulong physicalBase, ulong size, string inventoryID, string source, InterruptDescriptor? interrupt = null, bool polling = false, int platformDeviceID = -1)
	{
		PhysicalBase = physicalBase;
		Size = size;
		InventoryID = inventoryID;
		Source = source;
		Interrupt = interrupt;
		Polling = polling;
		PlatformDeviceID = platformDeviceID;
	}
}
