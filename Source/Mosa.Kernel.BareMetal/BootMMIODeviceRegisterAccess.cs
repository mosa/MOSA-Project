// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Performs naturally aligned volatile-width accesses within an acquired device mapping.
/// </summary>
public sealed class BootMMIODeviceRegisterAccess : IVirtIODeviceRegisterAccess
{
	public static BootMMIODeviceRegisterAccess Instance { get; } = new BootMMIODeviceRegisterAccess();

	private BootMMIODeviceRegisterAccess()
	{ }

	public byte Read8(DeviceMemoryRegion region, uint offset)
	{
		Platform.Interrupt.MemoryBarrier();
		return region.Memory.Read8(offset);
	}

	public ushort Read16(DeviceMemoryRegion region, uint offset)
	{
		Platform.Interrupt.MemoryBarrier();
		return region.Memory.Read16(offset);
	}

	public uint Read32(DeviceMemoryRegion region, uint offset)
	{
		Platform.Interrupt.MemoryBarrier();
		return region.Memory.Read32(offset);
	}

	public void Write8(DeviceMemoryRegion region, uint offset, byte value)
	{
		region.Memory.Write8(offset, value);
		Platform.Interrupt.MemoryBarrier();
	}

	public void Write16(DeviceMemoryRegion region, uint offset, ushort value)
	{
		region.Memory.Write16(offset, value);
		Platform.Interrupt.MemoryBarrier();
	}

	public void Write32(DeviceMemoryRegion region, uint offset, uint value)
	{
		region.Memory.Write32(offset, value);
		Platform.Interrupt.MemoryBarrier();
	}
}
