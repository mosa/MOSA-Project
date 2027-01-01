// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO.PCI;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.PCI;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// HAL-backed runtime for a replacement VirtIO framework driver.
/// </summary>
internal sealed class VirtIOFrameworkRuntime : IVirtIOFrameworkRuntime
{
	private readonly IVirtIOTransport transport;
	private readonly VirtIOHalMemoryAllocator allocator;
	private readonly VirtIOHalMemoryOrdering ordering;

	private VirtIOFrameworkRuntime(IVirtIOTransport transport, IVirtIOInitializationWait wait, BaseHardwareAbstraction hal)
	{
		this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
		Wait = wait ?? throw new ArgumentNullException(nameof(wait));
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		allocator = new VirtIOHalMemoryAllocator(hal);
		ordering = new VirtIOHalMemoryOrdering(hal);
	}

	public IVirtIOTransport Transport => transport;

	public IVirtIOInitializationWait Wait { get; }

	public IVirtIOMemoryAllocator Allocator => allocator;

	public IVirtIOMemoryOrdering Ordering => ordering;

	public static VirtIOFrameworkRuntime Create(Device device, BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIOPciRegionMapper mapper, uint expectedDeviceID, uint resetWaitIterations = 100000)
		=> Create(device, hal, wait, mapper, null, expectedDeviceID, resetWaitIterations);

	public static VirtIOFrameworkRuntime CreateAlternate(Device device, BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, uint expectedDeviceID, uint resetWaitIterations = 100000)
		=> Create(device, hal, wait, null, true, expectedDeviceID, resetWaitIterations);

	public static VirtIOFrameworkRuntime CreateMMIO(Device device, BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess, uint expectedDeviceID, uint resetWaitIterations = 100000)
	{
		if (device == null)
			throw new ArgumentNullException(nameof(device));
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (registerAccess == null)
			throw new ArgumentNullException(nameof(registerAccess));
		if (!(device.Configuration is MMIODeviceConfiguration configuration))
			throw new NotSupportedException("VirtIO MMIO requires an enumerated MMIO device");

		var mapping = hal.MapDeviceMemory(configuration.PhysicalBase, configuration.Size, DeviceMemoryAttributes.Uncached);
		var registers = new VirtIODeviceRegisterRegion(mapping, 0, registerAccess);
		if (!VirtIOMmioTransport.TryCreate(registers, wait, resetWaitIterations, out var transport, out var error))
			throw new InvalidOperationException(error ?? "VirtIO MMIO transport construction failed");
		if (transport.DeviceID != expectedDeviceID)
		{
			transport.TryDispose(out _);
			throw new InvalidOperationException("Unexpected VirtIO MMIO device identity");
		}

		try
		{
			return new VirtIOFrameworkRuntime(transport, wait, hal);
		}
		catch
		{
			transport.TryDispose(out _);
			throw;
		}
	}

	private static VirtIOFrameworkRuntime Create(Device device, BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIOPciRegionMapper mapper, bool? alternate, uint expectedDeviceID, uint resetWaitIterations)
	{
		if (device == null)
			throw new ArgumentNullException(nameof(device));
		if (hal == null)
			throw new NotSupportedException("VirtIO requires explicit DMA allocation and synchronization support");
		if (wait == null)
			throw new NotSupportedException("VirtIO requires a bounded initialization wait");
		if (alternate != true && mapper == null)
			throw new NotSupportedException("VirtIO requires owned volatile PCI register mappings");
		if (!(device.Configuration is PCIDeviceConfiguration configuration))
			throw new NotSupportedException("This replacement driver currently requires an enumerated PCI device");
		if (!VirtIOPciTransport.TryGetDeviceID(configuration.VendorID, configuration.DeviceID, out var deviceID, out var error) || deviceID != expectedDeviceID)
			throw new InvalidOperationException(error ?? "Unexpected VirtIO PCI device identity");
		var bars = ConvertBars(configuration.BaseAddresses);
		var configurationSpace = new VirtIOPciControllerConfigurationSpace(configuration);
		var created = alternate == true
			? VirtIOPciTransport.TryCreateAlternate(configurationSpace, bars, wait, resetWaitIterations, out var transport, out error)
			: VirtIOPciTransport.TryCreate(configurationSpace, bars, mapper, wait, resetWaitIterations, out transport, out error);
		if (!created)
			throw new InvalidOperationException(error ?? "VirtIO PCI transport construction failed");
		try
		{
			return new VirtIOFrameworkRuntime(transport, wait, hal);
		}
		catch
		{
			transport.TryDispose(out _);
			throw;
		}
	}

	public IVirtIOMemory AllocateFrameBuffer(uint size, uint alignment) => allocator.Allocate(size, alignment);

	public bool TryDispose(out string error) => transport.TryDispose(out error);

	private static IReadOnlyList<VirtIOPciBar> ConvertBars(BaseAddress[] addresses)
	{
		if (addresses == null)
			throw new ArgumentNullException(nameof(addresses));
		var bars = new List<VirtIOPciBar>(6);
		for (var index = 0; index < 6; index++)
			bars.Add(null);
		for (var index = 0; index < bars.Count && index < addresses.Length; index++)
		{
			var address = addresses[index];
			if (address == null || address.Region == AddressType.Undefined)
				continue;
			var kind = address.Region == AddressType.PortIO ? VirtIOPciBarKind.IO : address.Is64Bit ? VirtIOPciBarKind.Memory64 : VirtIOPciBarKind.Memory32;
			bars[index] = new VirtIOPciBar(kind, address.Address64, address.Size64, address.Prefetchable, address.IsUpper);
		}
		return bars;
	}
}
