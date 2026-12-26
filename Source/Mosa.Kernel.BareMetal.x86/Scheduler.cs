// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

[Mosa.Runtime.NoSafePoint]
public static class Scheduler
{
	public static class IRQ
	{
		public const int Start = 251;
		public const int SystemCall = 252;
		public const int Clock = 0x20;
		public const int ThreadYield = 253;
		public const int ThreadTermination = 254;
	}

	public static void Start()
	{
		Native.Cli();
		Native.Int(IRQ.Start);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void Yield() => Native.Int(IRQ.ThreadYield);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void Idle()
	{
		Native.Hlt();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void SignalTermination()
	{
		Native.Int(IRQ.ThreadTermination);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static object SignalSystemCall()
	{
		Native.Int(IRQ.SystemCall);
		return null;
	}

	public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress)
	{
		Debug.WriteLineM1("T", "scheduler", "x86_thread_stack.setup.begin");

		// Setup stack state
		stackTop.Store32(-4, 0);          // Zero Sentinel
		stackTop.Store32(-8, termAddress.ToInt32());  // Address of method that will raise a interrupt signal to terminate thread

		stackTop.Store32(-12, 0x00000202);// EFLAG
		stackTop.Store32(-16, 0x08);      // CS
		stackTop.Store32(-20, methodAddress.ToInt32()); // EIP

		stackTop.Store32(-24, 0);     // ErrorCode - not used
		stackTop.Store32(-28, 0);     // Interrupt Number - not used

		stackTop.Store32(-32, 0);     // EAX
		stackTop.Store32(-36, 0);     // ECX
		stackTop.Store32(-40, 0);     // EDX
		stackTop.Store32(-44, 0);     // EBX
		stackTop.Store32(-48, 0);     // ESP (original) - not used
		stackTop.Store32(-52, (stackTop - 8).ToInt32()); // EBP
		stackTop.Store32(-56, 0);     // ESI
		stackTop.Store32(-60, 0);     // EDI

		var frame = stackTop - 60;
		var extendedState = new Pointer((frame.ToUInt32() - 640) & 0xFFFFFFC0u);

		for (var offset = 0u; offset < 576; offset += 4)
			extendedState.Store32(offset, 0);

		extendedState.Store16(0, 0x037F);
		extendedState.Store32(24, 0x1F80);
		extendedState.Store32(512, 3);

		Debug.WriteLineM1("T", "scheduler", "x86_thread_stack.setup.complete");

		return frame;
	}

	public static void SwitchToThread(Thread thread)
	{
		Native.InterruptReturn((uint)thread.StackStatePointer.ToInt32());
	}

	public static void SetReturnObject(Pointer stackTop, Pointer ob)
	{
		stackTop.Store32(-32, ob.ToInt32());    // EAX
	}
}

#pragma warning disable CA1060 // Compiler intrinsic, not an operating-system P/Invoke.
internal static class SchedulerNativeMethods
{
	[DllImport("Mosa.Compiler.x86.Intrinsic::EnableInterruptsAndHalt")]
	internal static extern void EnableInterruptsAndHalt();
}
#pragma warning restore CA1060
