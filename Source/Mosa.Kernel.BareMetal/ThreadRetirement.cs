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

		Interlocked.Exchange(ref retiring.RetirementVerified, 1);
		retiring.Status = ThreadStatus.Terminated;
		return true;
	}

	internal static bool TryRecycle(Thread[] threads, int firstUserSlot, Thread retiring)
	{
		if (threads == null || retiring == null || retiring.Index < firstUserSlot || retiring.Index >= threads.Length ||
			retiring.SlotKind != Thread.RecyclableSlot || retiring.Status != ThreadStatus.Terminated ||
			Interlocked.CompareExchange(ref retiring.RetirementVerified, 0, 0) != 1 || retiring.OwnedMonitorCount != 0 ||
			retiring.ActiveSystemCall != null || retiring.IsGCParked ||
			Interlocked.CompareExchange(ref retiring.RecyclingClaim, 1, 0) != 0)
			return false;

		try
		{
			if (threads[retiring.Index] != retiring)
				return false;

			var replacement = new Thread(retiring.Index)
			{
				SlotKind = Thread.RecyclableSlot,
				CreationClaim = 1,
				RecycledStackBottom = retiring.StackBottom,
				RecycledStackTop = retiring.StackTop
			};
			threads[retiring.Index] = replacement;
			Interlocked.Exchange(ref replacement.CreationClaim, 0);
			return true;
		}
		finally
		{
			Interlocked.Exchange(ref retiring.RecyclingClaim, 0);
		}
	}
}
