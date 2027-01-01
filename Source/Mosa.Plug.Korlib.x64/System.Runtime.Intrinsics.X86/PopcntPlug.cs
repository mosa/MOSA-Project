// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.x64;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class PopcntPlug
{
	[Plug("System.Runtime.Intrinsics.X86.Popcnt::PopCount")]
	internal static uint PopCount(uint value) => Native.Popcnt32(value);

	[Plug("System.Runtime.Intrinsics.X86.Popcnt+X64::PopCount")]
	internal static ulong PopCount64(ulong value) => Native.Popcnt64(value);
}
