// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;

namespace Mosa.DeviceSystem.HardwareAbstraction;

// Host-test-only reflection probe. This file is not included in production projects.
internal static class DmaBufferHostProbe
{
	public static bool TryEnterLifetimeLock(DmaBuffer buffer, int millisecondsTimeout)
		=> TryEnterLock(buffer, typeof(DmaBuffer), millisecondsTimeout);

	public static bool TryEnterLock(object instance, System.Type type, int millisecondsTimeout)
	{
		var field = type.GetField("sync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		var sync = (object)field.GetValue(instance);
		var taken = false;
		Monitor.TryEnter(sync, millisecondsTimeout, ref taken);
		if (taken)
			Monitor.Exit(sync);
		return taken;
	}
}
