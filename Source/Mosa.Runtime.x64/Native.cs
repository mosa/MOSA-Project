// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Mosa.Runtime.x64;

/// <summary>
/// Provides stub methods for selected x64 native assembly instructions.
/// </summary>
#pragma warning disable CA1060 // Compiler intrinsics, not operating-system P/Invoke.
public static unsafe class Native
{
	#region Intrinsic Instructions

	[DllImport("Mosa.Compiler.x64.Intrinsic::Lidt")]
	public static extern void Lidt(ulong address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Cli")]
	public static extern void Cli();

	[DllImport("Mosa.Compiler.x64.Intrinsic::Lgdt")]
	public static extern void Lgdt(ulong address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Sgdt")]
	public static extern void Sgdt(ulong address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Ltr")]
	public static extern void Ltr(ulong selector);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Sti")]
	public static extern void Sti();

	[DllImport("Mosa.Compiler.x64.Intrinsic::In8")]
	public static extern byte In8(ushort address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::In16")]
	public static extern ushort In16(ushort address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::In32")]
	public static extern uint In32(ushort address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Out8")]
	public static extern void Out8(ushort address, byte value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Out16")]
	public static extern void Out16(ushort address, ushort value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Out32")]
	public static extern void Out32(ushort address, uint value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Nop")]
	public static extern void Nop();

	[DllImport("Mosa.Compiler.x64.Intrinsic::Hlt")]
	public static extern void Hlt();

	[DllImport("Mosa.Compiler.x64.Intrinsic::Invlpg")]
	public static extern void Invlpg(ulong address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CpuIdRAX")]
	public static extern ulong CpuIdRAX(ulong eax, ulong rcx);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CpuIdRBX")]
	public static extern ulong CpuIdRBX(ulong eax, ulong rcx);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CpuIdRCX")]
	public static extern ulong CpuIdRCX(ulong eax, ulong rcx);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CpuIdRDX")]
	public static extern ulong CpuIdRDX(ulong eax, ulong rcx);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Pause")]
	public static extern void Pause();

	[DllImport("Mosa.Compiler.x64.Intrinsic::Int")]
	public static extern void Int(byte interrupt);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Blsr32")]
	public static extern uint Blsr32(uint value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Blsr64")]
	public static extern ulong Blsr64(ulong value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Sqrtsd")]
	public static extern double Sqrtsd(double destination);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Sqrtss")]
	public static extern float Sqrtss(float destination);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Roundsd2Negative")]
	public static extern double Roundsd2Negative(double destination);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Roundsd2Positive")]
	public static extern double Roundsd2Positive(double destination);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Roundss2Negative")]
	public static extern float Roundss2Negative(float destination);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Roundss2Positive")]
	public static extern float Roundss2Positive(float destination);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Popcnt32")]
	public static extern uint Popcnt32(uint value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Popcnt64")]
	public static extern ulong Popcnt64(ulong value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Lzcnt32")]
	public static extern uint Lzcnt32(uint value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Lzcnt64")]
	public static extern ulong Lzcnt64(ulong value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Tzcnt32")]
	public static extern uint Tzcnt32(uint value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Tzcnt64")]
	public static extern ulong Tzcnt64(ulong value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::AndN32")]
	public static extern uint AndN32(uint left, uint right);

	[DllImport("Mosa.Compiler.x64.Intrinsic::AndN64")]
	public static extern ulong AndN64(ulong left, ulong right);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Sarx32")]
	public static extern uint Sarx32(uint value, uint count);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Sarx64")]
	public static extern ulong Sarx64(ulong value, ulong count);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Shlx32")]
	public static extern uint Shlx32(uint value, uint count);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Shlx64")]
	public static extern ulong Shlx64(ulong value, ulong count);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Shrx32")]
	public static extern uint Shrx32(uint value, uint count);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Shrx64")]
	public static extern ulong Shrx64(ulong value, ulong count);

	[DllImport("Mosa.Compiler.x64.Intrinsic::RdSeed32")]
	public static extern bool RdSeed32(out uint value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::RdSeed64")]
	public static extern bool RdSeed64(out ulong value);

	#endregion Intrinsic Instructions

	#region Intrinsic Methods

	[DllImport("Mosa.Compiler.x64.Intrinsic::BochsDebug")]
	public static extern void BochsDebug();

	[DllImport("Mosa.Compiler.x64.Intrinsic::SetCR0")]
	public static extern void SetCR0(ulong status);

	[DllImport("Mosa.Compiler.x64.Intrinsic::SetCR2")]
	public static extern void SetCR2(ulong status);

	[DllImport("Mosa.Compiler.x64.Intrinsic::SetCR3")]
	public static extern void SetCR3(ulong status);

	[DllImport("Mosa.Compiler.x64.Intrinsic::SetCR4")]
	public static extern void SetCR4(ulong status);

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetCR0")]
	public static extern ulong GetCR0();

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetCR2")]
	public static extern ulong GetCR2();

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetCR3")]
	public static extern ulong GetCR3();

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetCR4")]
	public static extern ulong GetCR4();

	[DllImport("Mosa.Compiler.x64.Intrinsic::Get8")]
	public static extern byte Get8(ulong address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Get16")]
	public static extern ushort Get16(ulong address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Get32")]
	public static extern uint Get32(ulong address);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Set8")]
	public static extern void Set8(ulong address, byte value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Set16")]
	public static extern void Set16(ulong address, ushort value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Set32")]
	public static extern void Set32(ulong address, uint value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetFS")]
	public static extern ulong GetFS();

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetCS")]
	public static extern ulong GetCS();

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetSS")]
	public static extern ulong GetSS();

	[DllImport("Mosa.Compiler.x64.Intrinsic::SetFS")]
	public static extern void SetFS(ulong value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Div")]
	public static extern uint Div(ulong n, uint d);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CmpXChgLoad32")]
	public static extern int CmpXChgLoad32(ref int location, int value, int comparand);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CmpXChgLoad32")]
	public static extern int CmpXChgLoad32(long location, int value, int comparand);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CmpXChgLoad64")]
	public static extern long CmpXChgLoad64(ref long location, long value, long comparand);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CmpXChgLoad64")]
	public static extern IntPtr CmpXChgLoad64(ref IntPtr location, IntPtr value, IntPtr comparand);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CmpXChgLoad64")]
	public static extern long CmpXChgLoad64(long location, long value, long comparand);

	[DllImport("Mosa.Compiler.x64.Intrinsic::XAddLoad32")]
	public static extern long XAddLoad32(ref int location, int value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::XAddLoad32")]
	public static extern int XAddLoad32(long location, int value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::XAddLoad64")]
	public static extern long XAddLoad64(ref long location, long value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::XAddLoad64")]
	public static extern long XAddLoad64(long location, long value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::XChgLoad32")]
	public static extern long XChgLoad32(ref int location, int value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::XChgLoad64")]
	public static extern long XChgLoad64(ref long location, long value);

	[DllImport("Mosa.Compiler.x64.Intrinsic::XChgLoad64")]
	public static extern long XChgLoad64(long location, long value);

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ0")]
	public static extern void IRQ0();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ1")]
	public static extern void IRQ1();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ2")]
	public static extern void IRQ2();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ3")]
	public static extern void IRQ3();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ4")]
	public static extern void IRQ4();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ5")]
	public static extern void IRQ5();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ6")]
	public static extern void IRQ6();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ7")]
	public static extern void IRQ7();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ8")]
	public static extern void IRQ8();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ9")]
	public static extern void IRQ9();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ10")]
	public static extern void IRQ10();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ11")]
	public static extern void IRQ11();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ12")]
	public static extern void IRQ12();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ13")]
	public static extern void IRQ13();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ14")]
	public static extern void IRQ14();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ15")]
	public static extern void IRQ15();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ16")]
	public static extern void IRQ16();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ17")]
	public static extern void IRQ17();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ18")]
	public static extern void IRQ18();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ19")]
	public static extern void IRQ19();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ20")]
	public static extern void IRQ20();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ21")]
	public static extern void IRQ21();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ22")]
	public static extern void IRQ22();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ23")]
	public static extern void IRQ23();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ24")]
	public static extern void IRQ24();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ25")]
	public static extern void IRQ25();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ26")]
	public static extern void IRQ26();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ27")]
	public static extern void IRQ27();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ28")]
	public static extern void IRQ28();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ29")]
	public static extern void IRQ29();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ30")]
	public static extern void IRQ30();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ31")]
	public static extern void IRQ31();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ32")]
	public static extern void IRQ32();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ33")]
	public static extern void IRQ33();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ34")]
	public static extern void IRQ34();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ35")]
	public static extern void IRQ35();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ36")]
	public static extern void IRQ36();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ37")]
	public static extern void IRQ37();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ38")]
	public static extern void IRQ38();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ39")]
	public static extern void IRQ39();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ40")]
	public static extern void IRQ40();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ41")]
	public static extern void IRQ41();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ42")]
	public static extern void IRQ42();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ43")]
	public static extern void IRQ43();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ44")]
	public static extern void IRQ44();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ45")]
	public static extern void IRQ45();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ46")]
	public static extern void IRQ46();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ47")]
	public static extern void IRQ47();

	[MethodImpl(MethodImplOptions.NoInlining)]
	[DllImport("Mosa.Compiler.x64.Intrinsic::IRQ48")]
	public static extern void IRQ48();

	[DllImport("Mosa.Compiler.x64.Intrinsic::SaveAndDisableInterrupts")]
	public static extern ulong SaveAndDisableInterrupts();

	[DllImport("Mosa.Compiler.x64.Intrinsic::DivideByZeroFault")]
	public static extern void DivideByZeroFault();

	[DllImport("Mosa.Compiler.x64.Intrinsic::DivideOverflowFault")]
	public static extern void DivideOverflowFault();

	[DllImport("Mosa.Compiler.x64.Intrinsic::FrameJump")]
	public static extern void FrameJump(Pointer rip, Pointer rsp, Pointer rbp, Pointer exceptionRegister);

	[DllImport("Mosa.Compiler.x64.Intrinsic::LocalHandlerJump")]
	public static extern void LocalHandlerJump(Pointer rip, Pointer rbp, Pointer exceptionRegister);

	[DllImport("Mosa.Compiler.x64.Intrinsic::CallExceptionFunclet")]
	public static extern uint CallExceptionFunclet(Pointer address, Pointer frame, ref ExceptionDispatchContext context,
		int contextSlotOffset, int objectSlotOffset, Pointer exceptionObject);

	[DllImport("Mosa.Compiler.x64.Intrinsic::ResumeExceptionFunclet")]
	public static extern void ResumeExceptionFunclet(Pointer context, uint status);

	[DllImport("Mosa.Compiler.x64.Intrinsic::FrameCall")]
	public static extern void FrameCall(ulong rip);

	[DllImport("Mosa.Compiler.x64.Intrinsic::FrameCallRetU8")]
	public static extern ulong FrameCallRetU8(ulong rip);

	[DllImport("Mosa.Compiler.x64.Intrinsic::FrameCallRetR8")]
	public static extern ulong FrameCallRetR8(ulong rip);

	[DllImport("Mosa.Compiler.x64.Intrinsic::InterruptReturn")]
	public static extern void InterruptReturn(ulong esp);

	[DllImport("Mosa.Compiler.x64.Intrinsic::AllocateStackSpace")]
	public static extern ulong AllocateStackSpace(ulong size);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Remainder")]
	public static extern float Remainder(float dividend, float divisor);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Remainder")]
	public static extern double Remainder(double dividend, double divisor);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Memcpy256")]
	public static extern void Memcpy256(void* destination, void* source);

	[DllImport("Mosa.Compiler.x64.Intrinsic::Memclr256")]
	public static extern void Memclr256(void* destination);

	#endregion Intrinsic Methods
}
