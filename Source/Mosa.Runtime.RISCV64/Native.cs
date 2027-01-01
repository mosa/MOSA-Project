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

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::FatalBreak")]
	public static extern void FatalBreak();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::Sret")]
	public static extern void Sret();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::Wfi")]
	public static extern void Wfi();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::GetInitialHeap")]
	public static extern Pointer GetInitialHeap();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::GetBootInfo")]
	public static extern Pointer GetBootInfo();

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

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::DeviceFence")]
	public static extern void DeviceFence();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::MmioLoad8")]
	public static extern byte MmioLoad8(Pointer address);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::MmioLoad16")]
	public static extern ushort MmioLoad16(Pointer address);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::MmioLoad32")]
	public static extern uint MmioLoad32(Pointer address);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::MmioStore8")]
	public static extern void MmioStore8(Pointer address, byte value);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::MmioStore16")]
	public static extern void MmioStore16(Pointer address, ushort value);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::MmioStore32")]
	public static extern void MmioStore32(Pointer address, uint value);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::FSqrt32")]
	public static extern float FSqrt(float value);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::FSqrt64")]
	public static extern double FSqrt(double value);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::InstallTrapEntry")]
	public static extern void InstallTrapEntry();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::EnableInterrupts")]
	public static extern void EnableInterrupts();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::DisableInterrupts")]
	public static extern void DisableInterrupts();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SaveAndDisableInterrupts")]
	public static extern uint SaveAndDisableInterrupts();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::RestoreInterrupts")]
	public static extern void RestoreInterrupts(uint state);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SetInterruptSources")]
	public static extern void SetInterruptSources(ulong sources);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SetTimerInterrupt")]
	public static extern void SetTimerInterrupt(bool enabled);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SetExternalInterrupt")]
	public static extern void SetExternalInterrupt(bool enabled);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SetSoftwareInterrupt")]
	public static extern void SetSoftwareInterrupt(bool enabled);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SetTimer")]
	public static extern void SetTimer(long deadline);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SwitchContext")]
	public static extern void SwitchContext(Pointer frame);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::SetTrapStackTop")]
	public static extern void SetTrapStackTop(Pointer stackTop);

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::TriggerSchedulerStart")]
	public static extern void TriggerSchedulerStart();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::TriggerSchedulerYield")]
	public static extern void TriggerSchedulerYield();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::TriggerThreadTermination")]
	public static extern void TriggerThreadTermination();

	[DllImport("Mosa.Compiler.RISCV64.Intrinsic::TriggerSchedulerSystemCall")]
	public static extern void TriggerSchedulerSystemCall();
}
