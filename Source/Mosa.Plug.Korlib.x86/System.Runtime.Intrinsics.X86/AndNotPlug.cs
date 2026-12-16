// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;
using Mosa.Runtime.x86;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class AndNotPlug
{
	[Plug("System.Runtime.Intrinsics.X86.Bmi1::AndNot")]
	internal static uint AndNot(uint left, uint right)
	{
		return Native.AndN32(left, right);
	}

}
