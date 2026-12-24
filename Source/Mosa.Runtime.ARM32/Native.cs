// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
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

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::ReadCPSR")]
	public static extern uint ReadCPSR();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::WriteCPSR")]
	public static extern void WriteCPSR(uint value);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::SetIRQStack")]
	public static extern void SetIRQStack(Pointer stackTop);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::WriteVectorBase")]
	public static extern void WriteVectorBase(Pointer address);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::CleanDataCacheLine")]
	public static extern void CleanDataCacheLine(Pointer address);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::InvalidateDataCacheLine")]
	public static extern void InvalidateDataCacheLine(Pointer address);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::InvalidateInstructionCache")]
	public static extern void InvalidateInstructionCache();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::DataSyncBarrier")]
	public static extern void DataSyncBarrier();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::Sev")]
	public static extern void SendEvent();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::InstructionSyncBarrier")]
	public static extern void InstructionSyncBarrier();

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::FrameJump")]
	public static extern void FrameJump(Pointer address, Pointer stack, Pointer frame, Pointer exceptionObject);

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

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::SquareRootDouble")]
	public static extern double SquareRoot(double value);

	#endregion Intrinsic
}
