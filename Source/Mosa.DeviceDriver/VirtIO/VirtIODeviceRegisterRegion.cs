// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Natural-width MMIO register access over an explicitly acquired device mapping.
/// The mapping provider is responsible for device/uncached attributes and volatile
/// access semantics; ConstrainedPointer alone does not provide those guarantees.
/// </summary>
public sealed class VirtIODeviceRegisterRegion : IVirtIOMmioRegisters
{
	private readonly DeviceMemoryRegion region;
	private readonly uint offset;
	private readonly IVirtIODeviceRegisterAccess access;

	public VirtIODeviceRegisterRegion(DeviceMemoryRegion region, uint offset, IVirtIODeviceRegisterAccess access)
	{
		this.region = region ?? throw new ArgumentNullException(nameof(region));
		this.access = access ?? throw new ArgumentNullException(nameof(access));
		if (!region.IsMapped || region.Size == 0 || region.MappingOffset > region.Memory.Size || region.Size > region.Memory.Size - region.MappingOffset)
			throw new ArgumentException("Device-memory mapping is null, empty, or inconsistent", nameof(region));
		var pointerLimit = DeviceAddressRange.GetPointerLimit(Mosa.Runtime.Pointer.Size);
		if (!DeviceAddressRange.TryValidate(region.PhysicalAddress, region.Size, ulong.MaxValue, out _) ||
			!DeviceAddressRange.TryValidate(region.Memory.Address.ToUInt64(), region.Memory.Size, pointerLimit, out _))
			throw new ArgumentOutOfRangeException(nameof(region), "Device-memory address range overflows");
		if (region.Size > uint.MaxValue || offset > region.Size)
			throw new ArgumentOutOfRangeException(nameof(offset));
		Size = (uint)region.Size - offset;
		this.offset = offset;
	}

	public uint Size { get; }

	public uint Read32(uint registerOffset) => access.Read32(region, CheckedOffset(registerOffset, 4));

	public void Write32(uint registerOffset, uint value) => access.Write32(region, CheckedOffset(registerOffset, 4), value);

	public byte ReadConfig8(uint configOffset) => access.Read8(region, CheckedConfigOffset(configOffset, 1));

	public ushort ReadConfig16(uint configOffset) => access.Read16(region, CheckedConfigOffset(configOffset, 2));

	public uint ReadConfig32(uint configOffset) => access.Read32(region, CheckedConfigOffset(configOffset, 4));

	public void WriteConfig8(uint configOffset, byte value) => access.Write8(region, CheckedConfigOffset(configOffset, 1), value);

	public void WriteConfig16(uint configOffset, ushort value) => access.Write16(region, CheckedConfigOffset(configOffset, 2), value);

	public void WriteConfig32(uint configOffset, uint value) => access.Write32(region, CheckedConfigOffset(configOffset, 4), value);

	private uint CheckedOffset(uint registerOffset, uint width)
	{
		if ((registerOffset & 3) != 0)
			throw new ArgumentException("MMIO control registers require aligned 32-bit access", nameof(registerOffset));
		CheckRange(registerOffset, width);
		return CheckedAbsoluteOffset(registerOffset, width, nameof(registerOffset));
	}

	private uint CheckedConfigOffset(uint configOffset, uint width)
	{
		if ((configOffset & (width - 1)) != 0)
			throw new ArgumentException("Device configuration access is not naturally aligned", nameof(configOffset));
		if (Size < VirtIOMmioRegisters.Config || configOffset > Size - VirtIOMmioRegisters.Config)
			throw new ArgumentOutOfRangeException(nameof(configOffset));
		if (width > Size - VirtIOMmioRegisters.Config - configOffset)
			throw new ArgumentOutOfRangeException(nameof(configOffset));
		var relativeOffset = VirtIOMmioRegisters.Config + configOffset;
		return CheckedAbsoluteOffset(relativeOffset, width, nameof(configOffset));
	}

	private uint CheckedAbsoluteOffset(uint relativeOffset, uint width, string parameterName)
	{
		var mappingRelativeOffset = AddOffset(relativeOffset);
		if (mappingRelativeOffset > uint.MaxValue - region.MappingOffset)
			throw new ArgumentOutOfRangeException(parameterName);
		var absoluteOffset = region.MappingOffset + mappingRelativeOffset;
		if (absoluteOffset > region.Memory.Size || width > region.Memory.Size - absoluteOffset)
			throw new ArgumentOutOfRangeException(parameterName);
		var cpuBase = region.Memory.Address.ToUInt64();
		if (cpuBase > ulong.MaxValue - absoluteOffset)
			throw new ArgumentOutOfRangeException(parameterName, "Device register CPU address range overflows");
		var cpuAddress = cpuBase + absoluteOffset;
		var physicalAddress = region.PhysicalAddress + mappingRelativeOffset;
		if (!DeviceAddressRange.TryValidate(cpuAddress, width, DeviceAddressRange.GetPointerLimit(Mosa.Runtime.Pointer.Size), out _) ||
			!DeviceAddressRange.TryValidate(physicalAddress, width, ulong.MaxValue, out _))
			throw new ArgumentOutOfRangeException(parameterName, "Device register address range overflows");
		if (((cpuAddress | physicalAddress) & (width - 1)) != 0)
			throw new ArgumentException("Device register address is not naturally aligned", parameterName);
		return absoluteOffset;
	}

	private void CheckRange(uint relativeOffset, uint width)
	{
		if (relativeOffset > Size || width > Size - relativeOffset)
			throw new ArgumentOutOfRangeException(nameof(relativeOffset));
	}

	private uint AddOffset(uint relativeOffset)
	{
		if (relativeOffset > uint.MaxValue - offset)
			throw new ArgumentOutOfRangeException(nameof(relativeOffset));
		return offset + relativeOffset;
	}
}

/// <summary>
/// Platform-provided device-register operations. Implementations must preserve
/// natural width, alignment, and volatile device semantics.
/// </summary>
public interface IVirtIODeviceRegisterAccess
{
	byte Read8(DeviceMemoryRegion region, uint offset);

	ushort Read16(DeviceMemoryRegion region, uint offset);

	uint Read32(DeviceMemoryRegion region, uint offset);

	void Write8(DeviceMemoryRegion region, uint offset, byte value);

	void Write16(DeviceMemoryRegion region, uint offset, ushort value);

	void Write32(DeviceMemoryRegion region, uint offset, uint value);
}
