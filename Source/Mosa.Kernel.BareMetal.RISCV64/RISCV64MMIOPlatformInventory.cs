// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Converts validated firmware VirtIO slots into polling MMIO devices.</summary>
internal sealed class RISCV64MMIOPlatformInventory : IMMIOPlatformInventory, IMMIODeviceIdentityReader
{
	private IReadOnlyList<MMIODeviceConfiguration> devices;

	public IReadOnlyList<MMIODeviceConfiguration> GetDevices()
	{
		if (devices != null)
			return devices;
		var configurations = new List<MMIODeviceConfiguration>((int)PlatformInventory.MmioDeviceCount);
		for (var index = 0; index < (int)PlatformInventory.MmioDeviceCount; index++)
		{
			var device = PlatformInventory.GetMmioDevice(index);
			configurations.Add(new MMIODeviceConfiguration(device.Address, device.Size,
				"dtb-virtio-mmio-" + index, "riscv64-dtb", polling: true, platformDeviceID: index));
		}
		devices = configurations;
		return devices;
	}

	public bool TryReadIdentity(MMIODeviceConfiguration configuration, out uint deviceID, out uint vendorID)
	{
		deviceID = 0;
		vendorID = 0;
		if (configuration == null || !PlatformInventory.IsMmioDeviceRange(configuration.PhysicalBase, configuration.Size))
			return false;
		try
		{
			var mapping = HAL.MapDeviceMemory(configuration.PhysicalBase, configuration.Size, DeviceMemoryAttributes.Uncached);
			var registers = new VirtIODeviceRegisterRegion(mapping, 0, RISCV64MMIODeviceRegisterAccess.Instance);
			if (registers.Size < VirtIOMmioRegisters.VendorID + 4 ||
				registers.Read32(VirtIOMmioRegisters.MagicValue) != VirtIOMmioRegisters.Magic ||
				registers.Read32(VirtIOMmioRegisters.Version) != VirtIOMmioRegisters.ModernVersion)
				return false;
			deviceID = registers.Read32(VirtIOMmioRegisters.DeviceID);
			vendorID = registers.Read32(VirtIOMmioRegisters.VendorID);
			return true;
		}
		catch (Exception exception)
		{
			Debug.WriteLine("RISC-V MMIO identity failed: ", exception.Message);
			return false;
		}
	}
}

internal sealed class RISCV64MMIODeviceRegisterAccess : IVirtIODeviceRegisterAccess
{
	internal static RISCV64MMIODeviceRegisterAccess Instance { get; } = new();

	private RISCV64MMIODeviceRegisterAccess()
	{ }

	public byte Read8(DeviceMemoryRegion region, uint offset)
	{
		Native.DeviceFence();
		return Native.MmioLoad8(CheckedAddress(region, offset, 1));
	}

	public ushort Read16(DeviceMemoryRegion region, uint offset)
	{
		Native.DeviceFence();
		return Native.MmioLoad16(CheckedAddress(region, offset, 2));
	}

	public uint Read32(DeviceMemoryRegion region, uint offset)
	{
		Native.DeviceFence();
		return Native.MmioLoad32(CheckedAddress(region, offset, 4));
	}

	public void Write8(DeviceMemoryRegion region, uint offset, byte value)
	{
		Native.MmioStore8(CheckedAddress(region, offset, 1), value);
		Native.DeviceFence();
	}

	public void Write16(DeviceMemoryRegion region, uint offset, ushort value)
	{
		Native.MmioStore16(CheckedAddress(region, offset, 2), value);
		Native.DeviceFence();
	}

	public void Write32(DeviceMemoryRegion region, uint offset, uint value)
	{
		Native.MmioStore32(CheckedAddress(region, offset, 4), value);
		Native.DeviceFence();
	}

	private static Pointer CheckedAddress(DeviceMemoryRegion region, uint offset, uint width)
	{
		if (region == null || !region.IsMapped || offset > region.Memory.Size || width > region.Memory.Size - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		var address = region.Memory.Address.ToUInt64();
		if (address > ulong.MaxValue - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		address += offset;
		if ((address & (width - 1)) != 0)
			throw new ArgumentException("MMIO access is not naturally aligned", nameof(offset));
		return new Pointer(address);
	}
}
