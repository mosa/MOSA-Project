// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.x64;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class LzcntPlug
{
	[Plug("System.Runtime.Intrinsics.X86.Lzcnt::LeadingZeroCount")]
	internal static uint LeadingZeroCount(uint value) => Native.Lzcnt32(value);

	[Plug("System.Runtime.Intrinsics.X86.Lzcnt+X64::LeadingZeroCount")]
	internal static ulong LeadingZeroCount64(ulong value) => Native.Lzcnt64(value);
}
