// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.Intel;

public static class CmosDiagnostics
{
	private sealed class Reader : ICmosReader
	{
		public byte Read(byte index) => RTC.Get(index);
	}

	public static void Report()
	{
		if (!Debug.IsEnabled)
			return;

		if (!CmosClock.TryRead(new Reader(), out var clock))
		{
			Debug.WriteLineM1("W", "firmware", "cmos.clock_unavailable");
			return;
		}

		Debug.WriteLineM1Date("I", "firmware", "cmos.date", "year2_month_day", clock.Year, clock.Month, clock.Day);
		Debug.WriteLineM1Time("I", "firmware", "cmos.time", "hour_minute_second", clock.Hour, clock.Minute, clock.Second);
		Debug.WriteLineM1("I", "firmware", "cmos.clock_mode", "binary", (clock.Mode & 0x04) != 0 ? 1UL : 0UL, "hour24", (clock.Mode & 0x02) != 0 ? 1UL : 0UL);

		var equipment = RTC.Get(0x14);
		var baseMemoryKiB = (ushort)(RTC.Get(0x15) | (RTC.Get(0x16) << 8));
		var extendedMemoryKiB = (ushort)(RTC.Get(0x17) | (RTC.Get(0x18) << 8));

		Debug.WriteLineM1Hex("I", "firmware", "cmos.legacy_equipment", "raw", equipment);
		Debug.WriteLineM1("I", "firmware", "cmos.legacy_memory", "base_kib", baseMemoryKiB, "extended_kib", extendedMemoryKiB);
	}
}
