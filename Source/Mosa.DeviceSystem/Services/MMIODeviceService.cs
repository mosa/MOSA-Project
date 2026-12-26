// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.Services;

/// <summary>
/// Enumerates platform-described MMIO devices without probing unassigned addresses.
/// </summary>
public sealed class MMIODeviceService : BaseService
{
	private readonly IMMIOPlatformInventory inventory;
	private readonly IMMIODeviceIdentityReader identityReader;
	private readonly List<MMIODeviceConfiguration> accepted = new List<MMIODeviceConfiguration>();
	private DeviceService deviceService;

	public MMIODeviceService(IMMIOPlatformInventory inventory, IMMIODeviceIdentityReader identityReader)
	{
		this.inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
		this.identityReader = identityReader ?? throw new ArgumentNullException(nameof(identityReader));
	}

	public IReadOnlyList<MMIODeviceConfiguration> AcceptedDevices => accepted.ToArray();

	protected override void Initialize()
	{
		deviceService = ServiceManager.GetFirstService<DeviceService>();
		if (deviceService == null)
			throw new InvalidOperationException("MMIO device service requires a device service");

		var configurations = inventory.GetDevices();
		if (configurations == null)
			throw new InvalidOperationException("MMIO inventory returned null");

		for (var index = 0; index < configurations.Count; index++)
		{
			try
			{
				ProcessConfiguration(configurations[index]);
			}
			catch (Exception exception)
			{
				HAL.DebugWriteLine("MMIO inventory entry failed: " + exception.Message);
			}
		}
	}

	private void ProcessConfiguration(MMIODeviceConfiguration configuration)
	{
		if (!TryValidate(configuration, out var error))
		{
			HAL.DebugWriteLine("Invalid MMIO inventory entry: " + error);
			return;
		}

		for (var index = 0; index < accepted.Count; index++)
		{
			var other = accepted[index];
			if (configuration.PhysicalBase == other.PhysicalBase)
			{
				HAL.DebugWriteLine("Duplicate MMIO physical base ignored: " + configuration.InventoryID);
				return;
			}
			if (RangesOverlap(configuration, other))
			{
				HAL.DebugWriteLine("Overlapping MMIO inventory entry ignored: " + configuration.InventoryID);
				return;
			}
		}

		if (!configuration.Polling && !configuration.Interrupt.HasValue)
		{
			HAL.DebugWriteLine("MMIO device requires an interrupt or explicit polling: " + configuration.InventoryID);
			return;
		}

		accepted.Add(configuration);
		if (!identityReader.TryReadIdentity(configuration, out var deviceID, out var vendorID))
		{
			HAL.DebugWriteLine("Unable to read MMIO device identity: " + configuration.InventoryID);
			return;
		}
		if (deviceID == 0)
			return; // Unpopulated VirtIO-MMIO slot.

		MMIODeviceDriverRegistryEntry matched = null;
		var drivers = deviceService.GetDeviceDrivers(DeviceBusType.MMIO);
		for (var index = 0; index < drivers.Count; index++)
		{
			if (drivers[index] is MMIODeviceDriverRegistryEntry driver && driver.IsMatch(configuration, deviceID, vendorID))
			{
				if (matched != null)
				{
					HAL.DebugWriteLine("Ambiguous MMIO driver match ignored: " + configuration.InventoryID);
					return;
				}
				matched = driver;
			}
		}

		var memoryRegions = new List<AddressRegion>
		{
			new AddressRegion(new Pointer(configuration.PhysicalBase), checked((uint)configuration.Size))
		};
		var resources = configuration.Polling
			? new HardwareResources(new List<IOPortRegion>(), memoryRegions, (InterruptDescriptor?)null)
			: new HardwareResources(new List<IOPortRegion>(), memoryRegions, configuration.Interrupt);
		if (matched == null)
		{
			deviceService.Initialize(null, null, true, configuration, resources, DeviceBusType.MMIO);
			return;
		}

		deviceService.Initialize(matched, null, matched.AutoStart, configuration, resources, DeviceBusType.MMIO);
	}

	private static bool TryValidate(MMIODeviceConfiguration configuration, out string error)
	{
		error = null;
		if (configuration == null)
		{
			error = "null configuration";
			return false;
		}
		if (configuration.Size == 0 || configuration.Size > uint.MaxValue || configuration.PhysicalBase > ulong.MaxValue - (configuration.Size - 1))
		{
			error = "invalid or overflowing memory range";
			return false;
		}
		var pointerLimit = Pointer.Size == 4 ? uint.MaxValue : ulong.MaxValue;
		if (configuration.PhysicalBase + configuration.Size - 1 > pointerLimit)
		{
			error = "memory range exceeds the target pointer width";
			return false;
		}
		if (string.IsNullOrEmpty(configuration.InventoryID))
		{
			error = "missing inventory ID";
			return false;
		}
		return true;
	}

	private static bool RangesOverlap(MMIODeviceConfiguration first, MMIODeviceConfiguration second)
		=> first.PhysicalBase <= second.PhysicalBase + second.Size - 1 && second.PhysicalBase <= first.PhysicalBase + first.Size - 1;
}
