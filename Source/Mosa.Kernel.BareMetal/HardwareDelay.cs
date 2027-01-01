// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

internal interface IHardwareDelayCounter
{
	uint Frequency { get; }

	uint Mask { get; }

	uint Read();
}

internal static class HardwareDelay
{
	internal const uint PollLimit = 10000000;

	internal static bool Wait(IHardwareDelayCounter counter, uint microseconds, uint pollLimit = PollLimit)
	{
		if (microseconds == 0)
			return true;

		var frequency = counter.Frequency;
		var mask = counter.Mask;
		if (frequency == 0 || mask == 0 || (mask & unchecked(mask + 1)) != 0)
			return false;

		// One extra tick accounts for the unknown phase of the initial counter sample.
		var ticks = ((ulong)microseconds * frequency + 999999) / 1000000 + 1;
		if (ticks > mask / 2)
			return false;

		var start = counter.Read() & mask;
		for (var i = 0u; i < pollLimit; i++)
			if ((unchecked(counter.Read() - start) & mask) >= ticks)
				return true;

		return false;
	}
}
