// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.x64;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class Bmi1Plug
{
	[Plug("System.Runtime.Intrinsics.X86.Bmi1::AndNot")]
	internal static uint AndNot(uint left, uint right) => Native.AndN32(left, right);

	[Plug("System.Runtime.Intrinsics.X86.Bmi1+X64::AndNot")]
	internal static ulong AndNot64(ulong left, ulong right) => Native.AndN64(left, right);

	[Plug("System.Runtime.Intrinsics.X86.Bmi1::TrailingZeroCount")]
	internal static uint TrailingZeroCount(uint value) => Native.Tzcnt32(value);

	[Plug("System.Runtime.Intrinsics.X86.Bmi1+X64::TrailingZeroCount")]
	internal static ulong TrailingZeroCount64(ulong value) => Native.Tzcnt64(value);

	[Plug("System.Runtime.Intrinsics.X86.Bmi1::ResetLowestSetBit")]
	internal static uint ResetLowestSetBit(uint value) => Native.Blsr32(value);

	[Plug("System.Runtime.Intrinsics.X86.Bmi1+X64::ResetLowestSetBit")]
	internal static ulong ResetLowestSetBit64(ulong value) => Native.Blsr64(value);
}
