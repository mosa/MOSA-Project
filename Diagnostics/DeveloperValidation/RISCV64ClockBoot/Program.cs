// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

public static class Program
{
	public static void Main()
	{
		Platform.Setup(Pointer.Zero);
		Platform.Initialize();
		Debug.Enable();

		var frequency = Platform.GetPerformanceCounterFrequency();
		var firstCounter = Platform.ReadPerformanceCounter();
		var firstUptimeValid = Platform.TryGetUptime(out var firstUptime);
		var firstTime = Platform.GetTime();
		var start = Native.ReadCsrrs(0xC01);
		while (Native.ReadCsrrs(0xC01) - start < 2000000)
			Native.Nop();
		var secondCounter = Platform.ReadPerformanceCounter();
		var secondUptimeValid = Platform.TryGetUptime(out var secondUptime);
		var secondTime = Platform.GetTime();

		Debug.WriteLineM1("I", "clock", "counter.frequency", "hz", frequency);
		Debug.WriteLineM1("I", "clock", "counter.delta", "ticks", unchecked(secondCounter - firstCounter));
		Debug.WriteLineM1("I", "clock", "uptime.first", "tenths", firstUptime);
		Debug.WriteLineM1("I", "clock", "uptime.second", "tenths", secondUptime);
		Debug.WriteLineM1("I", "clock", "rtc.year", "value", firstTime.Year);
		Debug.WriteLineM1("I", "clock", "rtc.month", "value", firstTime.Month);
		Debug.WriteLineM1("I", "clock", "rtc.day", "value", firstTime.Day);
		Debug.WriteLineM1("I", "clock", "rtc.hour", "value", firstTime.Hour);
		Debug.WriteLineM1("I", "clock", "rtc.minute", "value", firstTime.Minute);
		Debug.WriteLineM1("I", "clock", "rtc.second", "value", firstTime.Second);
		Debug.WriteLineM1("I", "clock", "rtc.later.year", "value", secondTime.Year);

		var success = frequency == 10000000 && firstUptimeValid && secondUptimeValid &&
			secondUptime >= firstUptime && unchecked(secondCounter - firstCounter) >= 1000000 &&
			firstTime.Year == 2026 && firstTime.Month == 1 && firstTime.Day == 2 &&
			firstTime.Hour == 3 && firstTime.Minute == 4 && firstTime.Second >= 5 &&
			secondTime.Year == firstTime.Year && secondTime.Month == firstTime.Month && secondTime.Day == firstTime.Day;
		WriteLine(success ? "MOSA-RV64-CLOCK" : "FAIL");
		new Pointer(0x100000).Store32(0, success ? 0x5555u : 1u);
		while (true)
			Native.Nop();
	}

	private static void WriteLine(string value)
	{
		foreach (var character in value)
			new Pointer(0x10000000).Store8(0, (byte)character);
		new Pointer(0x10000000).Store8(0, (byte)'\n');
	}
}
