// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.HardwareAbstraction;

/// <summary>
/// A watchdog that can be stopped before a managed power transition.
/// </summary>
public interface IWatchdogDevice
{
	bool StopWatchdog();
}
