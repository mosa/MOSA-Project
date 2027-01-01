// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Acquires an owned set of direct memory-BAR capability mappings.
/// Every returned region is capability-relative and must provide device-register
/// semantics; ordinary cached memory is not sufficient. If Map throws, it must
/// release any partial acquisition before propagating the exception.
/// </summary>
public interface IVirtIOPciRegionMapper
{
	IVirtIOPciMappingSession Map(IReadOnlyList<VirtIOPciBar> bars, VirtIOPciCapability common, VirtIOPciCapability notify, VirtIOPciCapability isr, VirtIOPciCapability device);
}

/// <summary>
/// Owns all mappings acquired for one PCI transport. Release must be retryable
/// after failure and must invalidate every region before returning successfully.
/// </summary>
public interface IVirtIOPciMappingSession : IDisposable
{
	IVirtIOPciRegisterRegion Common { get; }

	IVirtIOPciRegisterRegion Notify { get; }

	IVirtIOPciRegisterRegion ISR { get; }

	IVirtIOPciRegisterRegion Device { get; }
}
