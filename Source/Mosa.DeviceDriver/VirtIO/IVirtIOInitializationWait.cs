// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Provides bounded waiting for transport status changes without assuming a wall clock.
/// </summary>
public interface IVirtIOInitializationWait
{
	bool WaitUntil(VirtIOStatusCondition condition, uint maximumIterations);
}

public delegate bool VirtIOStatusCondition();
