// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Owns the logical lifetime of regions sharing alternate PCI-CFG windows.
/// </summary>
internal sealed class VirtIOPciAlternateMappingSession : IVirtIOPciMappingSession
{
	private readonly object sync;
	private readonly VirtIOPciConfigurationWindow commonWindow;
	private readonly VirtIOPciConfigurationWindow notifyWindow;
	private readonly VirtIOPciConfigurationWindow isrWindow;
	private readonly VirtIOPciConfigurationWindow deviceWindow;
	private bool disposed;

	public VirtIOPciAlternateMappingSession(IVirtIOPciConfigurationSpace configuration, IReadOnlyList<VirtIOPciBar> bars, VirtIOPciAlternateCapability alternate, VirtIOPciCapability common, VirtIOPciCapability notify, VirtIOPciCapability isr, VirtIOPciCapability device)
	{
		if (alternate == null)
			throw new ArgumentNullException(nameof(alternate));
		if (configuration == null)
			throw new ArgumentNullException(nameof(configuration));
		sync = configuration is VirtIOPciControllerConfigurationSpace controllerSpace ? controllerSpace.Sync : configuration;
		commonWindow = CreateWindow(configuration, bars, alternate, common);
		notifyWindow = CreateWindow(configuration, bars, alternate, notify);
		isrWindow = CreateWindow(configuration, bars, alternate, isr);
		deviceWindow = device == null ? null : CreateWindow(configuration, bars, alternate, device);
	}

	public IVirtIOPciRegisterRegion Common => commonWindow;

	public IVirtIOPciRegisterRegion Notify => notifyWindow;

	public IVirtIOPciRegisterRegion ISR => isrWindow;

	public IVirtIOPciRegisterRegion Device => deviceWindow;

	public void Dispose()
	{
		lock (sync)
		{
			if (disposed)
				return;
			disposed = true;
			commonWindow.Invalidate();
			notifyWindow.Invalidate();
			isrWindow.Invalidate();
			deviceWindow?.Invalidate();
		}
	}

	private static VirtIOPciConfigurationWindow CreateWindow(IVirtIOPciConfigurationSpace configuration, IReadOnlyList<VirtIOPciBar> bars, VirtIOPciAlternateCapability alternate, VirtIOPciCapability target)
	{
		if (target == null)
			throw new ArgumentNullException(nameof(target));
		return new VirtIOPciConfigurationWindow(configuration, alternate, target, bars);
	}
}
