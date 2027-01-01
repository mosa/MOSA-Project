// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
internal static class ProcessorAdmission
{
	internal static int TryStart(ref int state) => Interlocked.CompareExchange(ref state, 1, 0);

	internal static bool TryRevoke(ref int state) => Interlocked.CompareExchange(ref state, -1, 0) == 0;
}
