// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.RISCV64;

/// <summary>
/// Describes the initial register state used to enter a managed thread through
/// the common supervisor trap restore path.
/// </summary>
public static class ThreadFrameLayout
{
	public const ulong InitialStatus = 0x120; // SPP and SPIE; sret enters S-mode with SIE set

	public static ulong InitialStackPointer(ulong stackTop) => stackTop - (ulong)TrapFrame.StackTopReserveSize;

	public static ulong InitialFramePointer(ulong stackTop) => InitialStackPointer(stackTop);

	public static int EntryRegisterOffset => TrapFrame.RegisterOffset(8);

	public static int TerminationRegisterOffset => TrapFrame.RegisterOffset(1);
}
