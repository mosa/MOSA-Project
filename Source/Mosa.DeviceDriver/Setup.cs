// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.PCI;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.Generic;
using Mosa.DeviceSystem.Framework.ISA;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.Framework.PCI;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceDriver.VirtIO.Devices;

namespace Mosa.DeviceDriver;

/// <summary>
/// Includes a method to get all device drivers that should be initialized by a kernel. Note that this is only a helper method and a
/// kernel may not use it, and may choose to load specific drivers instead. In a future release however, this method will be removed
/// in favor of having an attribute associated to each device driver class, effectively telling which device drivers are registered for
/// initialization.
/// </summary>
public static class Setup
{
	public static List<DeviceDriverRegistryEntry> GetDeviceDriverRegistryEntries() => CreateDeviceDriverRegistryEntries();

	public static List<DeviceDriverRegistryEntry> GetDeviceDriverRegistryEntries(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIOPciRegionMapper mapper)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (mapper == null)
			throw new ArgumentNullException(nameof(mapper));

		var entries = CreateDeviceDriverRegistryEntries();
		entries.Add(new PCIDeviceDriverRegistryEntry
		{
			Name = "VirtIONet",
			Platform = hal.PlatformArchitecture,
			VendorID = 0x1AF4,
			DeviceID = 0x1041,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			PollingOnly = true,
			RequiresLegacyResources = false,
			HasIRQ = false,
			Factory = () => new VirtIO.Devices.VirtIONet(hal, wait, mapper)
		});
		entries.Add(new PCIDeviceDriverRegistryEntry
		{
			Name = "VirtIOGPU",
			Platform = hal.PlatformArchitecture,
			VendorID = 0x1AF4,
			DeviceID = 0x1050,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			PollingOnly = true,
			RequiresLegacyResources = false,
			HasIRQ = false,
			Factory = () => new VirtIO.Devices.VirtIOGPU(hal, wait, mapper)
		});
		return entries;
	}

	public static List<DeviceDriverRegistryEntry> GetAlternatePciDeviceDriverRegistryEntries(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, bool includeGpu = false)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));

		var entries = CreateDeviceDriverRegistryEntries();
		entries.Add(new PCIDeviceDriverRegistryEntry
		{
			Name = "VirtIONet",
			Platform = hal.PlatformArchitecture,
			VendorID = 0x1AF4,
			DeviceID = 0x1041,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			PollingOnly = true,
			RequiresLegacyResources = false,
			HasIRQ = false,
			Factory = () => new VirtIO.Devices.VirtIONet(hal, wait, true)
		});
		if (includeGpu)
			entries.Add(new PCIDeviceDriverRegistryEntry
			{
				Name = "VirtIOGPU",
				Platform = hal.PlatformArchitecture,
				VendorID = 0x1AF4,
				DeviceID = 0x1050,
				PCIFields = PCIField.VendorID | PCIField.DeviceID,
				PollingOnly = true,
				RequiresLegacyResources = false,
				HasIRQ = false,
				Factory = () => new VirtIO.Devices.VirtIOGPU(hal, wait, true)
			});
		return entries;
	}

	public static List<DeviceDriverRegistryEntry> GetMMIODeviceDriverRegistryEntries(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess, bool polling = true)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (registerAccess == null)
			throw new ArgumentNullException(nameof(registerAccess));

		return new List<DeviceDriverRegistryEntry>
		{
			new MMIODeviceDriverRegistryEntry
			{
				Name = "VirtIONet-MMIO",
				Platform = hal.PlatformArchitecture,
				DeviceID = 1,
				MatchVendorID = false,
				PollingOnly = polling,
				HasIRQ = !polling,
				RequiresLegacyResources = false,
				Factory = () => new VirtIO.Devices.VirtIONet(hal, wait, registerAccess)
			},
			new MMIODeviceDriverRegistryEntry
			{
				Name = "VirtIOBlock-MMIO",
				Platform = hal.PlatformArchitecture,
				DeviceID = 2,
				MatchVendorID = false,
				PollingOnly = polling,
				HasIRQ = !polling,
				RequiresLegacyResources = false,
				Factory = () => new VirtIOBlock(hal, wait, registerAccess)
			},
			new MMIODeviceDriverRegistryEntry
			{
				Name = "VirtIOInput-MMIO",
				Platform = hal.PlatformArchitecture,
				DeviceID = 18,
				MatchVendorID = false,
				PollingOnly = polling,
				HasIRQ = !polling,
				RequiresLegacyResources = false,
				ConfigurationFactory = configuration => CreateInputDriver(configuration, hal, wait, registerAccess)
			}
		};
	}

	private static BaseDeviceDriver CreateInputDriver(MMIODeviceConfiguration configuration, BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess)
	{
		var device = new Device { Configuration = configuration };
		var runtime = VirtIOFrameworkRuntime.CreateMMIO(device, hal, wait, registerAccess, 18);
		try
		{
			var role = VirtIOInputProtocol.QueryRole(runtime.Transport, out _, out _);
			return role switch
			{
				VirtIOInputRole.Keyboard => new VirtIOInputKeyboard(runtime),
				VirtIOInputRole.RelativePointer => new VirtIOInputMouse(runtime),
				_ => throw new NotSupportedException("Unsupported VirtIO input capabilities"),
			};
		}
		catch
		{
			runtime.TryDispose(out _);
			throw;
		}
	}

	private static List<DeviceDriverRegistryEntry> CreateDeviceDriverRegistryEntries() => new List<DeviceDriverRegistryEntry>
	{
		new GenericDeviceDriverRegistryEntry
		{
			Name = "ACPI",
			Platform = PlatformArchitecture.X86AndX64 | PlatformArchitecture.ARM32,
			HasIRQ = false,
			Factory = () => new ACPI.ACPIDriver()
		},

		new ISADeviceDriverRegistryEntry
		{
			Name = "StandardKeyboard",
			Platform = PlatformArchitecture.X86AndX64,
			AutoLoad = true,
			BasePort = 0x60,
			PortRange = 1,
			AltBasePort = 0x64,
			AltPortRange = 1,
			IRQ = 1,
			Factory = () => new ISA.StandardKeyboard()
		},

		new ISADeviceDriverRegistryEntry
		{
			Name = "StandardMouse",
			Platform = PlatformArchitecture.X86AndX64,
			AutoLoad = true,
			BasePort = 0x60,
			PortRange = 1,
			AltBasePort = 0x64,
			AltPortRange = 1,
			IRQ = 12,
			Factory = () => new ISA.StandardMouse()
		},

		new ISADeviceDriverRegistryEntry
		{
			Name = "PCIController",
			Platform = PlatformArchitecture.X86AndX64,
			AutoLoad = true,
			BasePort = 0x0CF8,
			PortRange = 8,
			HasIRQ = false,
			Factory = () => new ISA.PCIController()
		},

		new ISADeviceDriverRegistryEntry
		{
			Name = "IDEController",
			Platform = PlatformArchitecture.X86AndX64,
			AutoLoad = true,
			BasePort = 0x1F0,
			PortRange = 8,
			AltBasePort = 0x3F6,
			AltPortRange = 8,
			HasIRQ = false,
			Factory = () => new ISA.IDEController()
		},

		new ISADeviceDriverRegistryEntry
		{
			Name = "IDEController (Secondary)",
			Platform = PlatformArchitecture.X86AndX64,
			AutoLoad = true,
			BasePort = 0x170,
			PortRange = 8,
			AltBasePort = 0x376,
			AltPortRange = 8,
			ForceOption = "ide2",
			HasIRQ = false,
			Factory = () => new ISA.IDEController()
		},

		// Future: Clarify how these 4-series controllers are differentiated in PCI (right now most are pointing to the same device?)
		new PCIDeviceDriverRegistryEntry
		{
			Name = "Intel4SeriesChipsetDRAMController",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x2E10,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.Intel4SeriesChipsetDRAMController()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "Intel4SeriesChipsetIntegratedGraphicsController",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x2E10,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.Intel4SeriesChipsetIntegratedGraphicsController2E10()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "Intel4SeriesChipsetIntegratedGraphicsController2E13",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x2E13,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.Intel4SeriesChipsetIntegratedGraphicsController2E13()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelEthernetController82540EM",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x100E,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.IntelEthernetController82540EM()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelEthernetController82545EM",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x100F,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.IntelEthernetController82545EM()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelEthernetController82574L",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x10D3,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.IntelEthernetController82574L()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "VMwareVMXNET3",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x15AD,
			DeviceID = 0x07B0,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.VMware.VMwareVMXNET3()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "VirtIOBlock",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x1AF4,
			DeviceID = 0x1042,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.VirtIO.Devices.VirtIOBlock()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "Intel4SeriesChipsetPCIExpressRootPort",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x2E10,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.Intel4SeriesChipsetPCIExpressRootPort()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "Intel4SeriesChipsetPCIExpressRootPort",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x2E10,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.Intel4SeriesChipsetPCIExpressRootPort()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelTCOWatchdog",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x3A14,
			ClassCode = 0x06,
			SubClassCode = 0x01,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode,
			EnableDevice = false,
			Factory = () => new PCI.Intel.IntelTCOWatchdog()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelTCOWatchdog",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x3A16,
			ClassCode = 0x06,
			SubClassCode = 0x01,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode,
			EnableDevice = false,
			Factory = () => new PCI.Intel.IntelTCOWatchdog()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelTCOWatchdog",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x3A18,
			ClassCode = 0x06,
			SubClassCode = 0x01,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode,
			EnableDevice = false,
			Factory = () => new PCI.Intel.IntelTCOWatchdog()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelTCOWatchdog",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x3A1A,
			ClassCode = 0x06,
			SubClassCode = 0x01,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode,
			EnableDevice = false,
			Factory = () => new PCI.Intel.IntelTCOWatchdog()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "QEMUStandardVGA",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x1234,
			DeviceID = 0x1111,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			HasIRQ = false,
			EnableDevice = false,
			Factory = () => new PCI.QEMU.QEMUStandardVGA()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "Intel440FX",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x1237,
			ClassCode = 0x06,
			SubClassCode = 0x00,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode,
			Factory = () => new PCI.Intel.Intel440FX()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelPIIX3",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x7000,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.IntelPIIX3()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelPIIX4",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x7113,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.Intel.IntelPIIX4()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelGPIOController",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x0934,
			ClassCode = 0X0C,
			SubClassCode = 0x80,
			ProgIF = 0x00,
			RevisionID = 0x10,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode | PCIField.ProgIF | PCIField.RevisionID,
			Factory = () => new PCI.Intel.QuarkSoC.IntelGPIOController()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "IntelHSUART",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x0936,
			ClassCode = 0X07,
			SubClassCode = 0x80,
			ProgIF = 0x02,
			RevisionID = 0x10,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode | PCIField.ProgIF | PCIField.RevisionID,
			Factory = () => new PCI.Intel.QuarkSoC.IntelHSUART()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "PCIIDEInterface",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x8086,
			DeviceID = 0x7010,
			ClassCode = 0X01,
			SubClassCode = 0x01,
			ProgIF = 0x80,
			PCIFields = PCIField.VendorID | PCIField.DeviceID | PCIField.ClassCode | PCIField.SubClassCode | PCIField.ProgIF,
			Factory = () => new PCI.Intel.PCIIDEInterface()
		},

		new PCIDeviceDriverRegistryEntry
		{
			Name = "VMwareSVGA2",
			Platform = PlatformArchitecture.X86AndX64,
			VendorID = 0x15AD,
			DeviceID = 0x0405,
			PCIFields = PCIField.VendorID | PCIField.DeviceID,
			Factory = () => new PCI.VMware.VMwareSVGA2()
		}
	};
}
