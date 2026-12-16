// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.x64;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class RdSeedPlug
{
	[Plug("System.Runtime.Intrinsics.X86.RdSeed::GenerateSeed")]
	internal static bool GenerateSeed(out uint value)
	{
		return Native.RdSeed32(out value);
	}

	[Plug("System.Runtime.Intrinsics.X86.RdSeed+X64::GenerateSeed")]
	internal static bool GenerateSeed64(out ulong value)
	{
		return Native.RdSeed64(out value);
	}
}
