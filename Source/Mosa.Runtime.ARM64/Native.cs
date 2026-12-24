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

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::Yield")]
	public static extern void Yield();

	#endregion Intrinsic
}
