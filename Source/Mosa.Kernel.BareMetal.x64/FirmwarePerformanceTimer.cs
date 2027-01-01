// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
public static class FirmwarePerformanceTimer
{
	public const uint Frequency = 3579545;

	private static ushort port;

	public static bool IsAvailable => port != 0;

	public static uint CounterMask { get; private set; }

	internal static void Configure(ushort timerPort, bool is32Bit)
	{
		port = timerPort;
		CounterMask = is32Bit ? uint.MaxValue : 0xFFFFFFu;
	}

	public static uint ReadCounter()
	{
		if (!IsAvailable)
			throw new InvalidOperationException("ACPI I/O performance timer is unavailable.");
		return Native.In32(port) & CounterMask;
	}
}
