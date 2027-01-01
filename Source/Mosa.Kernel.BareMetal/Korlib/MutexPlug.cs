// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.Plug;

namespace Mosa.Kernel.BareMetal.Korlib;

public static class MutexPlug
{
	[Plug("System.Threading.Mutex::GetCurrentThreadId")]
	public static int GetCurrentThreadId() => (int)Scheduler.CurrentMonitorOwner;

	[Plug("System.Threading.Mutex::OnAcquired")]
	public static void OnAcquired(int owner) => Scheduler.RecordMonitorAcquired((uint)owner);

	[Plug("System.Threading.Mutex::OnReleased")]
	public static void OnReleased(int owner) => Scheduler.RecordMonitorReleased((uint)owner);

	[Plug("System.Threading.Mutex::GetClockResolution")]
	public static int GetClockResolution() => 100;

	[Plug("System.Threading.Mutex::GetTickCount")]
	public static int GetTickCount()
	{
		// The existing boot clock has 100 ms resolution. Platforms without it
		// cannot provide timed mutex waits; do not substitute an iteration count.
		if (!Platform.TryGetUptime(out var tenths))
			throw new PlatformNotSupportedException("Timed mutex waits require a monotonic boot clock.");

		return unchecked((int)(tenths * 100));
	}
}
