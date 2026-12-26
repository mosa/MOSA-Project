// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.HardwareAbstraction;

[Flags]
public enum DeviceMemoryAttributes : byte
{
	None = 0,
	Uncached = 1,
	WriteCombining = 2
}

/// <summary>
/// A CPU mapping of a physical device-memory region.
/// </summary>
public sealed class DeviceMemoryRegion
{
	public ConstrainedPointer Memory { get; }

	public ulong PhysicalAddress { get; }

	public ulong Size { get; }

	/// <summary>
	/// Byte offset from <see cref="Memory.Address"/> to <see cref="PhysicalAddress"/>.
	/// This is nonzero when a mapping was aligned down to a containing page.
	/// </summary>
	public uint MappingOffset { get; }

	public DeviceMemoryAttributes Attributes { get; }

	public bool IsMapped => !Memory.Address.IsNull && Memory.Size != 0;

	public DeviceMemoryRegion(ConstrainedPointer memory, ulong physicalAddress, ulong size, DeviceMemoryAttributes attributes)
		: this(memory, physicalAddress, size, attributes, 0)
	{ }

	public DeviceMemoryRegion(ConstrainedPointer memory, ulong physicalAddress, ulong size, DeviceMemoryAttributes attributes, uint mappingOffset)
	{
		Memory = memory;
		PhysicalAddress = physicalAddress;
		Size = size;
		Attributes = attributes;
		MappingOffset = mappingOffset;
	}
}
