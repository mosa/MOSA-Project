// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
internal static class Scheduler
{
	internal const byte StartVector = 251;
	internal const byte SystemCallVector = 252;
	internal const byte YieldVector = 253;
	internal const byte TerminationVector = 254;

	internal static bool IsEnabled => true;

	internal static void Start()
	{
		if (LimineSecondaryProcessors.IsAvailable && LimineSecondaryProcessors.ParkedCount > 0 && !ApStartup.StartupCompleted)
		{
			Debug.WriteLineM1("E", "scheduler", "x64_secondary_startup.unavailable");
			Debug.Fatal();
		}

		Native.Cli();
		// UEFI can leave the BSP's legacy scheduler timer masked.
		if (ApStartup.GetProcessorIndex() == 0 && !IoApicInterrupts.IsActive)
			PIC.EnableIRQ(0);

		Native.Int(StartVector);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static void Yield() => Native.Int(YieldVector);

	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static void Idle() => Native.Hlt();

	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static void SignalTermination() => Native.Int(TerminationVector);

	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static object SignalSystemCall()
	{
		Native.Int(SystemCallVector);
		return null;
	}

	internal static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress)
	{
		if (!IsEnabled)
			return Pointer.Zero;

		var frame = stackTop - 192;
		var extended = new Pointer((frame.ToUInt64() - 640) & ~63UL);

		for (var offset = 0u; offset < 576; offset += 8)
			extended.Store64(offset, 0UL);

		extended.Store16(0, 0x037F);
		extended.Store32(24, 0x1F80);
		extended.Store64(512, 3UL);
		(stackTop - 8).Store64(termAddress.ToUInt64());
		frame.Store64(136, methodAddress.ToUInt64());
		frame.Store64(144, Native.GetCS());
		frame.Store64(152, 0x202UL);
		frame.Store64(160, (stackTop - 8).ToUInt64());
		frame.Store64(168, Native.GetSS());
		return frame;
	}

	internal static void SwitchToThread(Thread thread) => Native.InterruptReturn(thread.StackStatePointer.ToUInt64());
}

#pragma warning disable CA1060 // Compiler intrinsic, not an operating-system P/Invoke.
internal static class SchedulerNativeMethods
{
	[DllImport("Mosa.Compiler.x64.Intrinsic::EnableInterruptsAndHalt")]
	internal static extern void EnableInterruptsAndHalt();
}
#pragma warning restore CA1060
