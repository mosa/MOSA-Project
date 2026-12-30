// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.InteropServices;

namespace Mosa.Runtime.RISCV64;

/// <summary>
/// Provides access to implemented RISC-V 64-bit instructions.
/// </summary>
#pragma warning disable CA1060 // Compiler intrinsics, not operating-system P/Invoke.
public static class Native
{
	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::Nop")]
	public static extern void Nop();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::Ebreak")]
	public static extern void Ebreak();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::GetInitialHeap")]
	public static extern Pointer GetInitialHeap();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrw")]
	public static extern ulong ReadCsrrw(ulong address);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrs")]
	public static extern ulong ReadCsrrs(ulong address);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrc")]
	public static extern ulong ReadCsrrc(ulong address);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::FrameJump")]
	public static extern void FrameJump(Pointer address, Pointer stack, Pointer frame, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::LocalHandlerJump")]
	public static extern void LocalHandlerJump(Pointer address, Pointer frame, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::ResumeExceptionFunclet")]
	public static extern void ResumeExceptionFunclet(Pointer context, uint status);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::CallExceptionFunclet")]
	public static extern uint CallExceptionFunclet(Pointer address, Pointer frame, ref ExceptionDispatchContext context,
		int contextSlotOffset, int objectSlotOffset, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange32")]
	public static extern int AtomicCompareExchange32(ref int location, int value, int comparand);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange32")]
	public static extern int AtomicCompareExchange32(long address, int value, int comparand);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange64")]
	public static extern long AtomicCompareExchange64(ref long location, long value, long comparand);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange64")]
	public static extern long AtomicCompareExchange64(long address, long value, long comparand);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange64")]
	public static extern IntPtr AtomicCompareExchange64(ref IntPtr location, IntPtr value, IntPtr comparand);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::Fence")]
	public static extern void Fence();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::FSqrt32")]
	public static extern float FSqrt(float value);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::FSqrt64")]
	public static extern double FSqrt(double value);
}
