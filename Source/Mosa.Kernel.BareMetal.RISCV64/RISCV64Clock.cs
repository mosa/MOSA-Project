// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Monotonic time-CSR services for the validated single-hart QEMU profile.</summary>
internal static class RISCV64Clock
{
	private const ulong TimeCsr = 0xC01;
	private static ulong start;
	private static ulong frequency;
	private static bool initialized;

	internal static void Initialize(ulong timerFrequency)
	{
		frequency = timerFrequency;
		start = Native.ReadCsrrs(TimeCsr);
		initialized = timerFrequency >= 10 && timerFrequency <= 10000000 && timerFrequency <= uint.MaxValue;
	}

	internal static bool TryGetUptime(out ulong tenths)
	{
		tenths = 0;
		if (!initialized)
			return false;
		var elapsed = unchecked(Native.ReadCsrrs(TimeCsr) - start);
		tenths = BootClockMath.ToTenths(elapsed, frequency);
		return true;
	}

	internal static uint GetPerformanceCounterFrequency() => initialized ? (uint)frequency : 0;

	internal static uint GetPerformanceCounterMask() => initialized ? uint.MaxValue : 0;

	internal static uint ReadPerformanceCounter() => initialized ? unchecked((uint)Native.ReadCsrrs(TimeCsr)) : 0;
}
