// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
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

	internal static bool IsEnabled => BootOptions.IsValue("x64-scheduler-test", "1") || BootOptions.IsValue("experimental-x64-nova", "1");

	internal static void Start()
	{
		if (!IsEnabled || (LimineSecondaryProcessors.IsRequested && !ApStartup.IsEnabled))
		{
			Debug.WriteLine("x64.Scheduler: experimental scheduler or secondary processor startup unavailable");
			Debug.Fatal();
		}
		Native.Cli();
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

		// Match the interrupt stub's saved-register frame and its aligned FXSAVE area.
		var frame = stackTop - 192;
		var extended = new Pointer((frame.ToUInt64() & ~15UL) - 512);
		extended.Store16(0, 0x037F);
		extended.Store32(24, 0x1F80);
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
