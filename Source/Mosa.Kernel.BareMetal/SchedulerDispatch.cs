// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
internal static class SchedulerDispatch
{
	private static int runnableCountLock;

	internal static int[] BuildCoreMap(ProcessorTopologyInfo[] topology, int slotCount)
	{
		var coreBySlot = new int[slotCount];
		for (var slot = 0; slot < slotCount; slot++)
		{
			coreBySlot[slot] = slot;
			if (topology == null || topology.Length != slotCount || topology[slot].Slot != slot ||
				topology[slot].PackageId == ProcessorTopologyInfo.UnknownId || topology[slot].CoreId == ProcessorTopologyInfo.UnknownId)
				continue;

			for (var previous = 0; previous < slot; previous++)
			{
				if (topology[previous].Slot == previous && topology[previous].PackageId == topology[slot].PackageId &&
					topology[previous].CoreId == topology[slot].CoreId)
				{
					coreBySlot[slot] = coreBySlot[previous];
					break;
				}
			}
		}

		return coreBySlot;
	}

	internal static int SelectLeastLoadedAndReserve(int[] runnableCounts, int[] coreBySlot = null)
	{
		AcquireRunnableCountLock();
		var processor = -1;
		var leastCoreLoad = int.MaxValue;
		var leastSlotLoad = int.MaxValue;
		for (var index = 0; index < runnableCounts.Length; index++)
		{
			var count = runnableCounts[index];
			if (count < 0)
				continue;

			var coreLoad = count;
			if (coreBySlot != null)
			{
				coreLoad = 0;
				for (var sibling = 0; sibling < runnableCounts.Length; sibling++)
				{
					if (coreBySlot[sibling] == coreBySlot[index] && runnableCounts[sibling] >= 0)
						coreLoad += runnableCounts[sibling];
				}
			}

			if (coreLoad > leastCoreLoad ||
				(coreLoad == leastCoreLoad && count > leastSlotLoad) ||
				(coreLoad == leastCoreLoad && count == leastSlotLoad && processor != 0))
				continue;

			processor = index;
			leastCoreLoad = coreLoad;
			leastSlotLoad = count;
		}

		runnableCounts[processor]++;
		ReleaseRunnableCountLock();
		return processor;
	}

	internal static void SetRunnableStatus(Thread thread, int[] runnableCounts, ThreadStatus status, bool isUserThread)
	{
		AcquireRunnableCountLock();
		var previousStatus = thread.Status;
		if (isUserThread && previousStatus != status && runnableCounts[thread.ProcessorIndex] >= 0)
		{
			if (previousStatus == ThreadStatus.Running)
				runnableCounts[thread.ProcessorIndex]--;
			if (status == ThreadStatus.Running)
				runnableCounts[thread.ProcessorIndex]++;
		}
		thread.Status = status;
		ReleaseRunnableCountLock();
	}

	internal static void RevokeProcessor(Thread[] threads, int firstUserSlot, int[] runnableCounts, int processor)
	{
		AcquireRunnableCountLock();
		for (var index = firstUserSlot; index < threads.Length; index++)
		{
			var thread = threads[index];
			if (thread.ProcessorIndex != processor)
				continue;
			thread.ProcessorIndex = 0;
			if (thread.Status == ThreadStatus.Running)
				runnableCounts[0]++;
		}
		runnableCounts[processor] = -1;
		ReleaseRunnableCountLock();
	}

	private static void AcquireRunnableCountLock()
	{
		while (Interlocked.CompareExchange(ref runnableCountLock, 1, 0) != 0)
			Platform.Interrupt.ServicePendingShootdown();
	}

	private static void ReleaseRunnableCountLock()
	{
		Interlocked.Exchange(ref runnableCountLock, 0);
	}

	// Each runnable thread receives a bounded turn before the scan advances, independent of priority.
	internal static Thread Select(Thread[] threads, Thread current, int firstUserSlot, int processorIndex, Thread idle, bool timerTick = false)
	{
		if (timerTick && current != null && current.Index >= firstUserSlot && current.Status == ThreadStatus.Running &&
			current.ProcessorIndex == processorIndex && Interlocked.CompareExchange(ref current.IdleWait, 0, 0) == 0 && current.RemainingQuantum > 1)
		{
			current.RemainingQuantum--;
			return current;
		}

		var count = threads.Length - firstUserSlot;
		var index = current == null || current.Index < firstUserSlot ? firstUserSlot - 1 : (int)current.Index;
		for (var inspected = 0; inspected < count; inspected++)
		{
			index++;
			if (index >= threads.Length)
				index = firstUserSlot;

			var candidate = threads[index];
			if (candidate.Status != ThreadStatus.Running)
				continue;

			// Ownership is sticky: no CPU may resume another CPU's saved stack, including during a switch.
			var owner = Interlocked.CompareExchange(ref candidate.ProcessorIndex, processorIndex, -1);
			if (owner == -1 || owner == processorIndex)
			{
				candidate.RemainingQuantum = candidate.PriorityValue;
				return candidate;
			}
		}

		return idle;
	}
}
