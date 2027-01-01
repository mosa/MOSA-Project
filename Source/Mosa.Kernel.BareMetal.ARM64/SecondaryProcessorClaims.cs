// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM64;

[NoSafePoint]
internal static class SecondaryProcessorClaims
{
	internal static bool TryClaim(int[] slots, int processor) => Interlocked.CompareExchange(ref slots[processor], 1, 0) == 0;
}
