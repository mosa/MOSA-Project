// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.PCI;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.PCI;

namespace Mosa.DeviceSystem.Services;

/// <summary>
/// Initializes and starts all PCI devices in the system.
/// </summary>
public class PCIDeviceService : BaseService
{
	private DeviceService deviceService;

	protected override void Initialize()
	{
		HAL.DebugWriteLine("M1 D pci initialize.begin");

		deviceService = ServiceManager.GetFirstService<DeviceService>();

		var controllerDevice = deviceService.GetFirstDevice<IPCIController>();
		if (controllerDevice?.DeviceDriver is not IPCIController pciController)
		{
			HAL.DebugWriteLine("M1 W pci controller.unavailable");
			return;
		}

		for (var bus = 0; bus <= byte.MaxValue; bus++)
			for (var slot = 0; slot < 32; slot++)
				for (var function = 0; function < 8; function++)
					CreateDevice((byte)bus, (byte)slot, (byte)function, controllerDevice, pciController);

		HAL.DebugWriteLine("M1 D pci initialize.complete");
	}

	private void CreateDevice(byte bus, byte slot, byte function, Device pciControllerDevice, IPCIController pciController)
	{
		var value = pciController.ReadConfig32(bus, slot, function, 0);

		if (value == 0xFFFFFFFF)
			return;

		// TODO: Check for duplicates

		var configuration = new PCIDeviceConfiguration(pciControllerDevice.Name, pciController, bus, slot, function);
		configuration.Initialize();

		// Find the best matching driver
		PCIDeviceDriverRegistryEntry matchedDriver = null;
		var matchPriority = 0;

		var drivers = deviceService.GetDeviceDrivers(DeviceBusType.PCI);
		foreach (var driver in drivers)
		{
			if (driver is not PCIDeviceDriverRegistryEntry pciDriver || !IsMatch(pciDriver, configuration))
				continue;

			var priority = GetMatchedPriority(pciDriver);
			if (priority <= 0 || (priority >= matchPriority && matchPriority != 0))
				continue;

			matchedDriver = pciDriver;
			matchPriority = priority;
		}

		StartDevice(matchedDriver, pciControllerDevice, configuration);
	}

	private void StartDevice(PCIDeviceDriverRegistryEntry driver, Device parentDevice, PCIDeviceConfiguration configuration)
	{
		var ioPortRegions = new List<IOPortRegion>();
		var memoryRegions = new List<AddressRegion>();

		if (driver == null || driver.RequiresLegacyResources)
			foreach (var baseAddress in configuration.BaseAddresses)
			{
				if (baseAddress == null || !baseAddress.IsAssigned)
					continue;
				if (baseAddress.Size64 == 0)
					throw new InvalidOperationException("Assigned PCI BAR has no size");

				switch (baseAddress.Region)
				{
					case AddressType.PortIO:
						if (baseAddress.Address64 > ushort.MaxValue || baseAddress.Size64 == 0 || baseAddress.Size64 > ushort.MaxValue || baseAddress.Size64 - 1 > ushort.MaxValue - baseAddress.Address64)
							throw new InvalidOperationException("PCI I/O BAR cannot be represented by legacy 16-bit port resources");
						ioPortRegions.Add(new IOPortRegion((ushort)baseAddress.Address64, (ushort)baseAddress.Size64));
						break;
					case AddressType.Memory:
						if (!baseAddress.IsLegacyRepresentable)
							throw new InvalidOperationException("PCI memory BAR cannot be represented by legacy resource mappings");
						memoryRegions.Add(new AddressRegion(new Mosa.Runtime.Pointer(baseAddress.Address64), (uint)baseAddress.Size64));
						break;
				}
			}

		var hardwareResources = driver != null && (driver.PollingOnly || !driver.HasIRQ)
			? new HardwareResources(ioPortRegions, memoryRegions, (InterruptDescriptor?)null)
			: new HardwareResources(ioPortRegions, memoryRegions, new InterruptDescriptor(configuration.IRQ, InterruptTrigger.Level, InterruptPolarity.ActiveLow));
		LogPciDevice(configuration);

		// No driver was found previously
		if (driver == null)
		{
			HAL.DebugWrite("M1 W pci driver.unmatched");
			WriteLocation(configuration);
			HAL.DebugWriteLine("");

			// It must be set to auto start, or else the device isn't registered in the framework
			deviceService.Initialize(null, parentDevice, true, configuration, hardwareResources, DeviceBusType.PCI);
			return;
		}

		var bdf = ((uint)configuration.Bus << 8) | ((uint)configuration.Slot << 3) | configuration.Function;
		HAL.DebugWriteLineM1Hex("I", "pci", "driver.matched", "name", driver.Name, "bdf", bdf);

		if (driver.EnableDevice)
			configuration.EnableDevice();
		if (driver.PollingOnly)
			configuration.CommandRegister = (ushort)(configuration.CommandRegister | PCICommand.InterruptDisable);

		var device = deviceService.Initialize(driver, parentDevice, driver.AutoStart, configuration, hardwareResources, DeviceBusType.PCI);
		if (driver.EnableDevice && device.Status != DeviceStatus.Online && device.Status != DeviceStatus.Initializing)
		{
			// DeviceService has already unwound driver initialization and performed
			// its own error handling. Do not recursively call Stop from this layer.
			configuration.DisableDevice();
		}
	}

	private static void WriteHexField(string name, ulong value)
	{
		HAL.DebugWrite(name);
		HAL.DebugWriteHex(value);
	}

	private static void WriteLocation(PCIDeviceConfiguration configuration)
	{
		WriteHexField(" bus=0x", configuration.Bus);
		WriteHexField(" slot=0x", configuration.Slot);
		WriteHexField(" function=0x", configuration.Function);
	}

	private static void LogPciDevice(PCIDeviceConfiguration configuration)
	{
		HAL.DebugWrite("M1 I pci device.discovered");
		WriteLocation(configuration);
		WriteHexField(" vendor=0x", configuration.VendorID);
		WriteHexField(" device=0x", configuration.DeviceID);
		WriteHexField(" class=0x", configuration.ClassCode);
		WriteHexField(" subclass=0x", configuration.SubClassCode);
		WriteHexField(" progif=0x", configuration.ProgIF);
		WriteHexField(" revision=0x", configuration.RevisionID);
		WriteHexField(" subsystem_vendor=0x", configuration.SubSystemVendorID);
		WriteHexField(" subsystem=0x", configuration.SubSystemID);
		WriteHexField(" irq=0x", configuration.IRQ);
		HAL.DebugWriteLine("");

		if (configuration.ClassCode == 1)
		{
			var mode = configuration.SubClassCode switch
			{
				1 => "ide",
				4 => "raid",
				6 when configuration.ProgIF == 1 => "ahci",
				6 => "sata",
				8 when configuration.ProgIF == 2 => "nvme",
				_ => "other"
			};

			HAL.DebugWrite("M1 I pci storage.configuration");
			WriteLocation(configuration);
			HAL.DebugWrite(" mode=");
			HAL.DebugWrite(mode);
			WriteHexField(" class=0x", configuration.ClassCode);
			WriteHexField(" subclass=0x", configuration.SubClassCode);
			WriteHexField(" progif=0x", configuration.ProgIF);
			WriteHexField(" command=0x", configuration.CommandRegister);
			WriteHexField(" status=0x", configuration.StatusRegister);
			HAL.DebugWriteLine("");
		}

		for (var i = 0; i < configuration.BaseAddresses.Length; i++)
		{
			var baseAddress = configuration.BaseAddresses[i];
			if (baseAddress == null || baseAddress.Size == 0)
				continue;

			var kind = baseAddress.Region == AddressType.Memory ? "memory" : baseAddress.Region == AddressType.PortIO ? "io" : "undefined";

			HAL.DebugWrite("M1 I pci bar.discovered");
			WriteLocation(configuration);
			WriteHexField(" index=0x", (ulong)i);
			HAL.DebugWrite(" kind=");
			HAL.DebugWrite(kind);
			WriteHexField(" address=0x", baseAddress.Address.ToUInt64());
			WriteHexField(" size=0x", baseAddress.Size);
			WriteHexField(" prefetchable=0x", baseAddress.Prefetchable ? 1UL : 0UL);
			HAL.DebugWriteLine("");
		}
	}

	private static bool HasFlag(PCIField list, PCIField match) => (int)(list & match) != 0;

	private static bool IsMatch(PCIDeviceDriverRegistryEntry driver, PCIDeviceConfiguration pciDeviceConfiguration)
	{
		if (HasFlag(driver.PCIFields, PCIField.VendorID) && driver.VendorID != pciDeviceConfiguration.VendorID)
			return false;

		if (HasFlag(driver.PCIFields, PCIField.DeviceID) && driver.DeviceID != pciDeviceConfiguration.DeviceID)
			return false;

		if (HasFlag(driver.PCIFields, PCIField.SubSystemID) && driver.SubSystemID != pciDeviceConfiguration.SubSystemID)
			return false;

		if (HasFlag(driver.PCIFields, PCIField.SubSystemVendorID) && driver.SubSystemVendorID != pciDeviceConfiguration.SubSystemVendorID)
			return false;

		if (HasFlag(driver.PCIFields, PCIField.ClassCode) && driver.ClassCode != pciDeviceConfiguration.ClassCode)
			return false;

		if (HasFlag(driver.PCIFields, PCIField.SubClassCode) && driver.SubClassCode != pciDeviceConfiguration.SubClassCode)
			return false;

		if (HasFlag(driver.PCIFields, PCIField.ProgIF) && driver.ProgIF != pciDeviceConfiguration.ProgIF)
			return false;

		if (HasFlag(driver.PCIFields, PCIField.RevisionID) && driver.RevisionID != pciDeviceConfiguration.RevisionID)
			return false;

		return true;
	}

	private static int GetMatchedPriority(PCIDeviceDriverRegistryEntry driver)
	{
		var vendorId = HasFlag(driver.PCIFields, PCIField.VendorID);
		var deviceId = HasFlag(driver.PCIFields, PCIField.DeviceID);
		var subSystemId = HasFlag(driver.PCIFields, PCIField.SubSystemID);
		var subSystemVendorId = HasFlag(driver.PCIFields, PCIField.SubSystemVendorID);
		var classCode = HasFlag(driver.PCIFields, PCIField.ClassCode);
		var subClassCode = HasFlag(driver.PCIFields, PCIField.SubClassCode);
		var progIf = HasFlag(driver.PCIFields, PCIField.ProgIF);
		var revisionId = HasFlag(driver.PCIFields, PCIField.RevisionID);

		switch (vendorId)
		{
			case true when deviceId && classCode && subClassCode && progIf && revisionId: return 1;
			case true when deviceId && classCode && subClassCode && progIf: return 2;
			case true when deviceId && subSystemVendorId && subSystemId && revisionId: return 3;
			case true when deviceId && subSystemVendorId && subSystemId: return 4;
			case true when deviceId && revisionId: return 5;
			case true when deviceId: return 6;
			default:
				{
					switch (classCode)
					{
						case true when subClassCode && progIf && revisionId: return 7;
						case true when subClassCode && progIf: return 8;
						case true when subClassCode && revisionId: return 9;
						case true when subClassCode: return 10;
					}
					break;
				}
		}

		return 0;
	}
}
