// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.x86;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class RdSeedPlug
{
	[Plug("System.Runtime.Intrinsics.X86.RdSeed::GenerateSeed")]
	internal static bool GenerateSeed(out uint value)
	{
		return Native.RdSeed32(out value);
	}

}
