// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Misc;

namespace Mosa.DeviceSystem.HardwareAbstraction;

/// <summary>
/// Contains the IRQ and a list of port-mapped I/O and memory regions of a device. It is used by the device driver implementation for
/// retrieving e.g. BARs (for PCI devices) and I/O ports (for ISA devices).
/// </summary>
public sealed class HardwareResources
{
	public List<AddressRegion> AddressRegions { get; }

	public List<IOPortRegion> IOPortRegions { get; }

	public byte IRQ => HasInterrupt && !CanRouteInterrupt
		? throw new InvalidOperationException("The interrupt cannot be represented as a legacy byte IRQ")
		: HasInterrupt ? (byte)Interrupt.Value.GlobalSystemInterrupt : (byte)0;

	public bool HasInterrupt { get; }

	public bool CanRouteInterrupt { get; }

	public InterruptDescriptor? Interrupt { get; }

	public HardwareResources(List<IOPortRegion> ioPortRegions, List<AddressRegion> addressRegions, byte irq = 0)
		: this(ioPortRegions, addressRegions, new InterruptDescriptor(irq), true)
	{ }

	public HardwareResources(List<IOPortRegion> ioPortRegions, List<AddressRegion> addressRegions, InterruptDescriptor? interrupt)
		: this(ioPortRegions, addressRegions, interrupt, interrupt.HasValue)
	{ }

	private HardwareResources(List<IOPortRegion> ioPortRegions, List<AddressRegion> addressRegions, InterruptDescriptor? interrupt, bool hasInterrupt)
	{
		IOPortRegions = ioPortRegions ?? throw new ArgumentNullException(nameof(ioPortRegions));
		AddressRegions = addressRegions ?? throw new ArgumentNullException(nameof(addressRegions));
		Interrupt = interrupt;
		HasInterrupt = hasInterrupt;
		CanRouteInterrupt = hasInterrupt && interrupt.Value.GlobalSystemInterrupt <= byte.MaxValue;
	}

	public IOPortReadWrite GetIOPortReadWrite(byte index, ushort offset) =>
		new IOPortReadWrite((ushort)(IOPortRegions[index].BaseIOPort + offset));

	public IOPortRead GetIOPortRead(byte index, ushort offset) =>
		new IOPortRead((ushort)(IOPortRegions[index].BaseIOPort + offset));

	public IOPortWrite GetIOPortWrite(byte index, ushort offset) =>
		new IOPortWrite((ushort)(IOPortRegions[index].BaseIOPort + offset));

	public ConstrainedPointer GetMemory(byte region)
	{
		var memory = HAL.GetPhysicalMemory(AddressRegions[region].Address, AddressRegions[region].Size);
		if (memory.Address.IsNull || memory.Size < AddressRegions[region].Size)
			throw new InvalidOperationException("Unable to map the complete device-memory region");
		return memory;
	}
}
