// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>A point-in-time observation of one active scheduler slot.</summary>
public readonly struct ThreadSnapshot
{
	public uint Index { get; }

	public uint ID { get; }

	public string Name { get; }

	public int ProcessorIndex { get; }

	public ThreadStatus Status { get; }

	public SchedulerPriority Priority { get; }

	public uint Ticks { get; }

	public uint RunTicks { get; }

	internal ThreadSnapshot(Thread thread, ThreadStatus status)
	{
		Index = thread.Index;
		ID = thread.ID;
		Name = thread.Name;
		ProcessorIndex = Interlocked.CompareExchange(ref thread.ProcessorIndex, 0, 0);
		Status = status;
		Priority = thread.Priority;
		Ticks = thread.Ticks;
		RunTicks = thread.RunTicks;
	}
}

[NoSafePoint]
internal static class ThreadSnapshots
{
	internal static int Capture(Thread[] threads, ThreadSnapshot[] destination, int startIndex)
	{
		if (destination == null)
			throw new ArgumentNullException(nameof(destination));
		if (startIndex < 0)
			throw new ArgumentOutOfRangeException(nameof(startIndex));
		if (threads == null)
			return 0;

		var count = 0;
		for (var index = 0; index < threads.Length; index++)
		{
			// Recycling replaces the object rather than reinitializing it. Holding this reference
			// therefore keeps the identity and processor assignment from different generations apart.
			var thread = threads[index];
			if (thread == null)
				continue;
			var status = thread.Status;
			if (status != ThreadStatus.Running && status != ThreadStatus.Sleeping && status != ThreadStatus.Terminating)
				continue;
			if (count >= startIndex && count - startIndex < destination.Length)
				destination[count - startIndex] = new ThreadSnapshot(thread, status);
			count++;
		}
		return count;
	}
}

[NoSafePoint]
internal static class SchedulerStatistics
{
	internal static bool IsIdle(Thread thread, int processorSlotCount) => thread != null &&
		(thread.Index < processorSlotCount || Interlocked.CompareExchange(ref thread.IdleWait, 0, 0) != 0);

	/// <summary>Credits a timer interrupt to the interrupted thread; returns true when it was idle.</summary>
	internal static bool RecordClockTick(Thread thread, int processorSlotCount)
	{
		if (IsIdle(thread, processorSlotCount))
			return true;
		if (thread != null)
			thread.RunTicks++;
		return false;
	}

	internal static void RecordDispatch(Thread thread, int processorSlotCount)
	{
		if (thread != null && !IsIdle(thread, processorSlotCount))
			thread.Ticks++;
	}
}
