// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Pure arithmetic for Goldfish RTC's nanosecond Unix timestamp.</summary>
internal static class GoldfishRtcMath
{
	internal static bool TryConvert(ulong nanoseconds, out Time time)
	{
		time = default;
		// A ulong nanosecond timestamp reaches only year 2554, far below
		// DateTime.MaxValue. Validate in seconds before scaling to 100 ns ticks.
		const ulong nanosecondsPerSecond = 1000000000UL;
		const ulong ticksPerSecond = 10000000UL;
		var seconds = nanoseconds / nanosecondsPerSecond;
		var maximumSeconds = (ulong)(DateTime.MaxValue.Ticks - DateTime.UnixEpoch.Ticks) / ticksPerSecond;
		if (seconds > maximumSeconds || seconds > long.MaxValue / ticksPerSecond)
			return false;
		var ticks = seconds * ticksPerSecond + nanoseconds % nanosecondsPerSecond / 100;
		if (ticks > (ulong)(DateTime.MaxValue.Ticks - DateTime.UnixEpoch.Ticks))
			return false;
		var date = DateTime.UnixEpoch.AddTicks((long)ticks);
		time = new Time((byte)date.Second, (byte)date.Minute, (byte)date.Hour,
			(byte)date.Day, (byte)date.Month, (ushort)date.Year);
		return true;
	}
}
