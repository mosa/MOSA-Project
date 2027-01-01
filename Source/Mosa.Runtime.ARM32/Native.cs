// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Mosa.Runtime.ARM32;

/// <summary>
/// Provides stub methods for selected ARM32 native assembly instructions.
/// </summary>
#pragma warning disable CA1060 // Compiler intrinsics, not operating-system P/Invoke.
public static class Native
{
	#region Intrinsic

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Nop")]
	public static extern void Nop();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Mcr")]
	public static extern uint Mcr(uint op1, uint op2, uint op3, uint op4, uint op5);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Mrc")]
	public static extern uint Mrc(uint op1, uint op2, uint op3, uint op4, uint op5);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::MrsCpsr")]
	public static extern uint MrsCpsr();

	/// <summary>Writes only the CPSR control field (bits 7:0).</summary>
	[DllImport("Mosa.Compiler.ARM32.Intrinsic::MsrCpsrControl")]
	public static extern void MsrCpsrControl(uint value);

	[NoSafePoint]
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void EnableInterrupts() => MsrCpsrControl(MrsCpsr() & ~(1u << 7));

	[NoSafePoint]
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void DisableInterrupts() => DisableInterrupts(MrsCpsr());

	[NoSafePoint]
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void DisableInterrupts(uint state) => MsrCpsrControl(state | (1u << 7));

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::SetIRQStack")]
	public static extern void SetIRQStack(Pointer stackTop);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::WriteVectorBase")]
	public static extern void WriteVectorBase(Pointer address);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::DccMvac")]
	public static extern void DccMvac(Pointer address);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::DcIvac")]
	public static extern void DcIvac(Pointer address);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Iciallu")]
	public static extern void Iciallu();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Dsb")]
	public static extern void Dsb();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Sev")]
	public static extern void Sev();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Isb")]
	public static extern void Isb();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::FrameJump")]
	public static extern void FrameJump(Pointer address, Pointer stack, Pointer frame, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::LocalHandlerJump")]
	public static extern void LocalHandlerJump(Pointer address, Pointer frame, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::CallExceptionFunclet")]
	public static extern uint CallExceptionFunclet(Pointer address, Pointer frame, ref ExceptionDispatchContext context,
		int contextSlotOffset, int objectSlotOffset, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::ResumeExceptionFunclet")]
	public static extern void ResumeExceptionFunclet(Pointer context, uint status);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::AtomicCompareExchange32")]
	public static extern int AtomicCompareExchange32(ref int location, int value, int comparand);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::AtomicCompareExchange32")]
	public static extern int AtomicCompareExchange32(int address, int value, int comparand);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::AtomicCompareExchange32")]
	public static extern IntPtr AtomicCompareExchange32(ref IntPtr location, IntPtr value, IntPtr comparand);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Dmb")]
	public static extern void Dmb();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Yield")]
	public static extern void Yield();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::VSqrt")]
	public static extern double VSqrt(double value);

	#endregion Intrinsic
}
