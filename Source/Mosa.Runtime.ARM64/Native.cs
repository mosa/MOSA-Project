// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.InteropServices;

namespace Mosa.Runtime.ARM64;

/// <summary>
/// Provides stub methods for selected ARM64 native assembly instructions.
/// </summary>
#pragma warning disable CA1060 // Compiler intrinsics, not operating-system P/Invoke.
public static class Native
{
	#region Intrinsic

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Nop")]
	public static extern void Nop();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::FSqrt32")]
	public static extern float FSqrt(float value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::FSqrt64")]
	public static extern double FSqrt(double value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Frintm32")]
	public static extern float Frintm(float value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Frintm64")]
	public static extern double Frintm(double value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::AtomicCompareExchange32")]
	public static extern int AtomicCompareExchange32(ref int location, int value, int comparand);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::AtomicCompareExchange32")]
	public static extern int AtomicCompareExchange32(long address, int value, int comparand);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::AtomicCompareExchange64")]
	public static extern long AtomicCompareExchange64(ref long location, long value, long comparand);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::AtomicCompareExchange64")]
	public static extern long AtomicCompareExchange64(long address, long value, long comparand);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::AtomicCompareExchange64")]
	public static extern IntPtr AtomicCompareExchange64(ref IntPtr location, IntPtr value, IntPtr comparand);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Dmb")]
	public static extern void Dmb();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Dsb")]
	public static extern void Dsb();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Sev")]
	public static extern void Sev();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::InstallVectors")]
	public static extern void InstallVectors();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::MrsMpidrEl1")]
	public static extern ulong MrsMpidrEl1();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadCurrentEl")]
	public static extern ulong ReadCurrentEl();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadSpSel")]
	public static extern ulong ReadSpSel();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::UseCurrentStackForExceptions")]
	public static extern void UseCurrentStackForExceptions();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadCounterFrequency")]
	public static extern ulong ReadCounterFrequency();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadInterruptAcknowledge")]
	public static extern ulong ReadInterruptAcknowledge();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::MsrIccEoir1El1")]
	public static extern void MsrIccEoir1El1(ulong interrupt);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::MrsDaif")]
	public static extern ulong MrsDaif();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::MsrDaif")]
	public static extern void MsrDaif(ulong state);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::SetPhysicalTimerValue")]
	public static extern void SetPhysicalTimerValue(long value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::SetPhysicalTimerControl")]
	public static extern void SetPhysicalTimerControl(long value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ConfigureGicCpuInterface")]
	public static extern void ConfigureGicCpuInterface();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::EnableInterrupts")]
	public static extern void EnableInterrupts();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::DisableInterrupts")]
	public static extern void DisableInterrupts();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::SwitchContext")]
	public static extern void SwitchContext(long context);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::FrameJump")]
	public static extern void FrameJump(Pointer address, Pointer stack, Pointer frame, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::LocalHandlerJump")]
	public static extern void LocalHandlerJump(Pointer address, Pointer frame, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::CallExceptionFunclet")]
	public static extern uint CallExceptionFunclet(Pointer address, Pointer frame, ref ExceptionDispatchContext context,
		int contextSlotOffset, int objectSlotOffset, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ResumeExceptionFunclet")]
	public static extern void ResumeExceptionFunclet(Pointer context, uint status);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerStart")]
	public static extern void TriggerSchedulerStart();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerYield")]
	public static extern void TriggerSchedulerYield();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerSystemCall")]
	public static extern void TriggerSchedulerSystemCall();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerThreadTermination")]
	public static extern void TriggerThreadTermination();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Wfi")]
	public static extern void Wfi();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Yield")]
	public static extern void Yield();

	#endregion Intrinsic
}
