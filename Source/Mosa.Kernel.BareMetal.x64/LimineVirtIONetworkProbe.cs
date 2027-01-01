// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.ISA;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.ISA;
using Mosa.DeviceSystem.Framework.PCI;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Network;
using Mosa.DeviceSystem.Services;

namespace Mosa.Kernel.BareMetal.x64;

/// <summary>
/// Opt-in single-CPU VirtIO network initialization probe over alternate PCI-CFG.
/// </summary>
public static class LimineVirtIONetworkProbe
{
	public static bool Run(BaseHardwareAbstraction hardware, out string error)
	{
		error = null;
		if (hardware == null)
			throw new ArgumentNullException(nameof(hardware));
		if (hardware.PlatformArchitecture != PlatformArchitecture.X64)
			throw new ArgumentException("The Limine probe requires x64", nameof(hardware));

		try
		{
			hardware.DisableInterrupts();
			HAL.Set(hardware);
			var wait = new VirtIOIterationWait(hardware.GetProcessorPause());
			var devices = new DeviceService();
			devices.RegisterDeviceDriver(CreatePciControllerEntry());
			devices.RegisterDeviceDriver(new PCIDeviceDriverRegistryEntry
			{
				Name = "VirtIONet",
				Platform = PlatformArchitecture.X64,
				BusType = DeviceBusType.PCI,
				VendorID = 0x1AF4,
				DeviceID = 0x1041,
				PCIFields = PCIField.VendorID | PCIField.DeviceID,
				PollingOnly = true,
				RequiresLegacyResources = false,
				HasIRQ = false,
				Factory = () => new VirtIONet(hardware, wait, true)
			});

			var services = new ServiceManager();
			services.AddService(devices);
			services.AddService(new ISADeviceService());
			services.AddService(new PCIDeviceService());

			var device = devices.GetFirstDevice<INetworkDevice>();
			if (device?.DeviceDriver is not INetworkDevice network)
			{
				error = "No modern VirtIO network device was initialized";
				hardware.DebugWriteLine("VIRTIO_X64_PROBE: " + error);
				return false;
			}
			if (device.Status != DeviceStatus.Online)
			{
				error = "VirtIO network device is not online: " + device.Status;
				hardware.DebugWriteLine("VIRTIO_X64_PROBE: " + error);
				return false;
			}

			var mac = network.MACAddress;
			if (mac == null || mac.Length != 6)
			{
				error = "VirtIO network returned an invalid MAC address";
				hardware.DebugWriteLine("VIRTIO_X64_PROBE: " + error);
				return false;
			}
			hardware.DebugWrite("VIRTIO_X64_INIT_OK MAC=");
			for (var index = 0; index < mac.Length; index++)
			{
				hardware.DebugWrite(HexDigit(mac[index] >> 4));
				hardware.DebugWrite(HexDigit(mac[index] & 0x0F));
			}
			hardware.DebugWriteLine(string.Empty);
			return true;
		}
		catch (Exception exception)
		{
			error = exception.Message;
			try
			{
				hardware.DebugWriteLine("VIRTIO_X64_PROBE_ERROR: " + error);
			}
			catch
			{
				// Preserve the initialization error if diagnostics also fail.
			}
			return false;
		}
	}

	private static string HexDigit(int value) => ((char)(value < 10 ? '0' + value : 'A' + value - 10)).ToString();

	private static ISADeviceDriverRegistryEntry CreatePciControllerEntry() => new ISADeviceDriverRegistryEntry
	{
		Name = "PCIController",
		Platform = PlatformArchitecture.X64,
		BusType = DeviceBusType.ISA,
		AutoLoad = true,
		BasePort = 0x0CF8,
		PortRange = 8,
		HasIRQ = false,
		Factory = () => new PCIController()
	};
}
