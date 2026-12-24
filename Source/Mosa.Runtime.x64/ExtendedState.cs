// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;

namespace Mosa.Runtime.x64;

#pragma warning disable CA1060 // Compiler intrinsics, not operating-system P/Invoke.
[NoSafePoint]
public static class ExtendedState
{
	/// <summary>
	/// Saves x87, MMX, XMM0-XMM15 and MXCSR state in 64-bit FXSAVE format to a writable,
	/// 16-byte aligned 512-byte area. AVX and other XSAVE-managed state are not included.
	/// </summary>
	[DllImport("Mosa.Compiler.x64.Intrinsic::Fxsave")]
	public static extern void Save(ulong address);

	/// <summary>
	/// Restores a valid 64-bit FXSAVE image from a readable, 16-byte aligned 512-byte area.
	/// Subsequent managed code may use and modify the restored floating-point registers.
	/// </summary>
	[DllImport("Mosa.Compiler.x64.Intrinsic::Fxrstor")]
	public static extern void Restore(ulong address);

	/// <summary>Sets XCR0 to x87 and SSE only. Requires XSAVE support and CR4.OSXSAVE enabled.</summary>
	[DllImport("Mosa.Compiler.x64.Intrinsic::XsetbvLegacy")]
	public static extern void ConfigureX87AndSse();
}
