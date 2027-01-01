// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

public static class BootClockMath
{
	public static ulong ToTenths(ulong ticks, ulong frequency)
	{
		if (frequency == 0 || frequency > 1000000000000000UL)
			throw new System.ArgumentOutOfRangeException(nameof(frequency));
		return ticks / frequency * 10 + ticks % frequency * 10 / frequency;
	}
}
