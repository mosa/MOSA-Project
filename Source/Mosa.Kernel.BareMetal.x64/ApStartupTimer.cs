// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
internal struct ApStartupTimer
{
	internal const uint TenMilliseconds = (FirmwarePerformanceTimer.Frequency + 99) / 100;
	internal const uint TwoHundredMicroseconds = (FirmwarePerformanceTimer.Frequency + 4999) / 5000;
	internal const uint FiftyMilliseconds = (FirmwarePerformanceTimer.Frequency + 19) / 20;
	internal const uint PollLimit = 10000000;

	private uint start;
	private uint ticks;
	private uint mask;

	internal bool Start(uint interval)
	{
		ticks = 0;
		if (!FirmwarePerformanceTimer.IsAvailable || interval == 0 || interval > FirmwarePerformanceTimer.CounterMask / 2)
			return false;

		mask = FirmwarePerformanceTimer.CounterMask;
		start = FirmwarePerformanceTimer.ReadCounter();
		ticks = interval;
		return true;
	}

	internal bool HasElapsed() => ticks != 0 && ((FirmwarePerformanceTimer.ReadCounter() - start) & mask) >= ticks;

	internal void Stop() => ticks = 0;

	internal static bool Delay(uint interval)
	{
		var timer = new ApStartupTimer();
		if (!timer.Start(interval))
			return false;

		for (var attempt = 0u; attempt < PollLimit; attempt++)
		{
			if (timer.HasElapsed())
				return true;
			Native.Pause();
		}
		return false;
	}
}
