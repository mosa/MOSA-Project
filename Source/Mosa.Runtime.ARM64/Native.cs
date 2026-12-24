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

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::InstallExceptionVectors")]
	public static extern void InstallExceptionVectors();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadMpidr")]
	public static extern ulong ReadMpidr();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadCounterFrequency")]
	public static extern ulong ReadCounterFrequency();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadInterruptAcknowledge")]
	public static extern ulong ReadInterruptAcknowledge();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::WriteEndOfInterrupt")]
	public static extern void WriteEndOfInterrupt(ulong interrupt);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ReadDaif")]
	public static extern ulong ReadDaif();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::WriteDaif")]
	public static extern void WriteDaif(ulong state);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::SetPhysicalTimerValue")]
	public static extern void SetPhysicalTimerValue(long value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::SetPhysicalTimerControl")]
	public static extern void SetPhysicalTimerControl(long value);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::ConfigureGicCpuInterface")]
	public static extern void ConfigureGicCpuInterface();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Enable")]
	public static extern void Enable();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Disable")]
	public static extern void Disable();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::SwitchContext")]
	public static extern void SwitchContext(long context);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerStart")]
	public static extern void TriggerSchedulerStart();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerYield")]
	public static extern void TriggerSchedulerYield();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerSystemCall")]
	public static extern void TriggerSchedulerSystemCall();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::TriggerThreadTermination")]
	public static extern void TriggerThreadTermination();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::WaitForInterrupt")]
	public static extern void Wfi();

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Yield")]
	public static extern void Yield();

	#endregion Intrinsic
}
