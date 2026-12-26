// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.x64;

public static class InterruptVector
{
	public const byte WakeupIpi = 245;
	public const byte Reschedule = 246;
	public const byte SchedulerTimer = 247;
	public const byte TlbShootdown = 248;
	public const byte GcStop = 249;
	public const byte UnitTestSignal = 250;
}
