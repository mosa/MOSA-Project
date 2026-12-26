// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using System.Text;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Supplies only the VirtIO-MMIO devices explicitly described by the boot command line.
/// </summary>
public sealed class BootMMIOPlatformInventory : IMMIOPlatformInventory, IMMIODeviceIdentityReader
{
	private const int MaximumCommandLineLength = 65536;
	private readonly bool polling;
	private IReadOnlyList<MMIODeviceConfiguration> devices;

	public BootMMIOPlatformInventory(bool polling = false)
	{
		this.polling = polling;
	}

	public IReadOnlyList<MMIODeviceConfiguration> GetDevices()
	{
		if (devices != null)
			return devices;

		try
		{
			var commandLine = ReadCommandLine();
			Debug.WriteLine("MMIO inventory command line: ", commandLine);
			devices = MMIOCommandLineInventory.Parse(commandLine, polling);
		}
		catch (System.Exception exception)
		{
			Debug.WriteLine("MMIO inventory acquisition or parse failed: ", exception.Message);
			devices = new List<MMIODeviceConfiguration>();
		}
		Debug.WriteLine("MMIO inventory device count: ", (ulong)devices.Count);
		return devices;
	}

	public bool TryReadIdentity(MMIODeviceConfiguration configuration, out uint deviceID, out uint vendorID)
	{
		deviceID = 0;
		vendorID = 0;
		if (configuration == null)
			return false;

		try
		{
			var mapping = HAL.MapDeviceMemory(configuration.PhysicalBase, configuration.Size, DeviceMemoryAttributes.Uncached);
			var registers = new VirtIODeviceRegisterRegion(mapping, 0, BootMMIODeviceRegisterAccess.Instance);
			var magic = registers.Read32(VirtIOMmioRegisters.MagicValue);
			var version = registers.Read32(VirtIOMmioRegisters.Version);
			deviceID = registers.Read32(VirtIOMmioRegisters.DeviceID);
			vendorID = registers.Read32(VirtIOMmioRegisters.VendorID);
			Debug.WriteLine("MMIO magic: ", new Hex(magic));
			Debug.WriteLine("MMIO version: ", new Hex(version));
			Debug.WriteLine("MMIO device ID: ", new Hex(deviceID));
			Debug.WriteLine("MMIO vendor ID: ", new Hex(vendorID));
			if (registers.Size < VirtIOMmioRegisters.VendorID + 4 || magic != VirtIOMmioRegisters.Magic || version != VirtIOMmioRegisters.ModernVersion)
				return false;

			return deviceID != 0;
		}
		catch (System.Exception exception)
		{
			Debug.WriteLine("MMIO identity read failed: ", exception.Message);
			return false;
		}
	}

	private static string ReadCommandLine()
	{
		// PVH and Firecracker provide their finalized inventory directly in the
		// start-info command line. QEMU MB1 needs its later fw_cfg copy.
		if (Multiboot.Protocol != BootProtocol.MultibootV1)
			return ReadPointerCommandLine(Multiboot.CommandLinePointer);

		var firmwareCommandLine = QemuFirmwareConfiguration.ReadKernelCommandLine();
		if (!string.IsNullOrEmpty(firmwareCommandLine))
			return firmwareCommandLine;

		return ReadPointerCommandLine(Multiboot.CommandLinePointer);
	}

	private static string ReadPointerCommandLine(Pointer pointer)
	{
		if (pointer.IsNull)
			return string.Empty;

		var builder = new StringBuilder();
		for (var index = 0; index < MaximumCommandLineLength; index++)
		{
			var value = pointer.Load8(index);
			if (value == 0)
				return builder.ToString();
			builder.Append((char)value);
		}

		throw new System.InvalidOperationException("Boot command line is not null-terminated within the supported bound");
	}
}
