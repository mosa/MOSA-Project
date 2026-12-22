// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
internal static class SchedulerDispatch
{
	internal static int ClaimNextProcessor(ref int nextProcessorIndex, int processorCount)
	{
		while (true)
		{
			var processor = Interlocked.CompareExchange(ref nextProcessorIndex, 0, 0);
			var nextProcessor = processor + 1 == processorCount ? 0 : processor + 1;
			if (Interlocked.CompareExchange(ref nextProcessorIndex, nextProcessor, processor) == processor)
				return processor;
		}
	}

	internal static Thread Select(Thread[] threads, Thread current, int firstUserSlot, int processorIndex, Thread idle)
	{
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
				return candidate;
		}

		return idle;
	}
}
