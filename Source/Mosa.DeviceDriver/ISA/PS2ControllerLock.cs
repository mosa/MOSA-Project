// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.ISA;

internal static class PS2ControllerLock
{
	private static InterruptSpinLock sync;

	[NoSafePoint]
	internal static uint Enter() => sync.Enter();

	[NoSafePoint]
	internal static void Exit(uint state) => sync.Exit(state);
}
