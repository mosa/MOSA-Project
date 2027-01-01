// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;

namespace Mosa.Runtime.x86;

#pragma warning disable CA1060 // Compiler intrinsics, not operating-system P/Invoke.
[NoSafePoint]
public static class ExtendedState
{
	/// <summary>
	/// Saves x87, MMX, XMM and MXCSR state to a writable, 16-byte aligned 512-byte area.
	/// </summary>
	[DllImport("Mosa.Compiler.x86.Intrinsic::Fxsave")]
	public static extern void Save(uint address);

	/// <summary>
	/// Restores a valid FXSAVE image from a readable, 16-byte aligned 512-byte area.
	/// </summary>
	[DllImport("Mosa.Compiler.x86.Intrinsic::Fxrstor")]
	public static extern void Restore(uint address);

	/// <summary>Sets XCR0 to x87 and SSE only. Requires XSAVE support and CR4.OSXSAVE enabled.</summary>
	[DllImport("Mosa.Compiler.x86.Intrinsic::XsetbvLegacy")]
	public static extern void ConfigureX87AndSse();
}
