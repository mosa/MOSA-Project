// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// Provides a monotonic clock from PIT channel 0 when no firmware performance
/// timer is available. The interrupt route must be established before starting.
/// </summary>
[NoSafePoint]
public static class PitPerformanceTimer
{
	public const uint InputFrequency = 1193182;
	public const uint Frequency = 1000;
	public const uint ReloadValue = InputFrequency / Frequency;

	private static int ticks;
	private static int started;
	private static int routeActive;

	public static bool IsAvailable => Interlocked.CompareExchange(ref started, 0, 0) != 0;

	internal static bool IsRouteActive => Interlocked.CompareExchange(ref routeActive, 0, 0) != 0;

	public static uint CounterMask => uint.MaxValue;

	public static bool Initialize()
	{
		if (IsAvailable)
			return true;
		Interlocked.Exchange(ref ticks, 0);
		Interlocked.Exchange(ref started, 0);
		Interlocked.Exchange(ref routeActive, 0);
		if (!LocalAPIC.IsInitialized || !MicrovmInterruptController.IsSupportedProfile)
		{
			Debug.WriteLineM1("E", "clock", "pit.interrupt_route_unavailable");
			return false;
		}

		var state = InterruptState.SaveAndDisable();
		try
		{
			// Channel 0, low/high byte, mode 2 (periodic rate generator), binary.
			Native.Out8(0x43, 0x34);
			Native.Out8(0x40, unchecked((byte)ReloadValue));
			Native.Out8(0x40, unchecked((byte)(ReloadValue >> 8)));
			Interlocked.Exchange(ref routeActive, 1);
			if (!MicrovmInterruptController.TryActivate())
			{
				Interlocked.Exchange(ref routeActive, 0);
				Debug.WriteLineM1("E", "clock", "pit.interrupt_route_unavailable");
				return false;
			}
		}
		finally
		{
			InterruptState.Restore(state);
		}

		for (var attempt = 0u; attempt < 1000000; attempt++)
		{
			if (((uint)Interlocked.CompareExchange(ref ticks, 0, 0)) != 0)
			{
				Interlocked.Exchange(ref started, 1);
				return true;
			}
			Native.Pause();
		}

		Interlocked.Exchange(ref routeActive, 0);
		MicrovmInterruptController.Reset();
		Debug.WriteLineM1("E", "clock", "pit.counter_stalled");
		return false;
	}

	[NoSafePoint]
	public static void OnInterrupt()
	{
		if (IsRouteActive)
			Interlocked.Increment(ref ticks);
	}

	public static uint ReadCounter() => IsAvailable ? (uint)Interlocked.CompareExchange(ref ticks, 0, 0) : 0;
}
