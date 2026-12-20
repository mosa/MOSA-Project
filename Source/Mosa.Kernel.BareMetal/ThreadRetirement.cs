// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
internal static class ThreadRetirement
{
	internal static bool TryMarkTerminated(Thread retiring, Thread current, Pointer interruptFrame)
	{
		if (retiring == null || current == null || retiring == current ||
			retiring.Status != ThreadStatus.Terminating || current.StackBottom.IsNull || retiring.StackBottom.IsNull ||
			interruptFrame < current.StackBottom || interruptFrame >= current.StackTop ||
			(retiring.StackBottom < current.StackTop && current.StackBottom < retiring.StackTop))
			return false;

		retiring.Status = ThreadStatus.Terminated;
		return true;
	}
}
