// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.x64;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.BareMetal.Nova.x64;

internal static class SmpValidation
{
	private const int WakeupStressCount = 32;
	private const uint OldValue = 0x13572468;
	private const uint NewValue = 0x24681357;
	private static Pointer aliases;
	private static Pointer replacement;
	private static int[] competitors;
	private static int[] workersBySlot;
	private static int ready;
	private static int remapped;
	private static int completed;
	private static int finished;

	internal static void Setup()
	{
		var count = Scheduler.ProcessorSlotCount;
		if (count < 2)
			Debug.Fatal();
		competitors = new int[count];
		workersBySlot = new int[count];
		var pages = VirtualPageAllocator.ReservePages((uint)count + 2);
		var original = VirtualPageAllocator.Allocate(pages);
		replacement = VirtualPageAllocator.Allocate(pages + Page.Size);
		pages.Store32(OldValue);
		(pages + Page.Size).Store32(NewValue);
		aliases = pages + 2 * Page.Size;
		for (var slot = 0; slot < count; slot++)
		{
			PageTable.MapVirtualAddressToPhysical(aliases + (uint)slot * Page.Size, original);
			Scheduler.CreateThreadOnProcessor(Worker, slot, "SMP validation");
			Scheduler.CreateThreadOnProcessor(Competitor, slot, "SMP timer validation");
		}
		Scheduler.CreateThreadOnProcessor(ValidateWakeupInterrupts, 0, "SMP wakeup validation");
	}

	private static void Worker()
	{
		var slot = Platform.Scheduler.GetProcessorIndex();
		var count = competitors.Length;
		if (slot < 0 || slot >= count)
			Debug.Fatal();
		Interlocked.Exchange(ref workersBySlot[slot], 1);
		for (var index = 0; index < count; index++)
			if ((aliases + (uint)index * Page.Size).Load32() != OldValue)
				Debug.Fatal();
		Interlocked.Increment(ref ready);
		while (Interlocked.CompareExchange(ref ready, 0, 0) != count)
			Native.Pause();
		PageTable.MapVirtualAddressToPhysical(aliases + (uint)slot * Page.Size, replacement);
		Interlocked.Increment(ref remapped);
		while (Interlocked.CompareExchange(ref remapped, 0, 0) != count)
			Native.Pause();
		for (var index = 0; index < count; index++)
			if ((aliases + (uint)index * Page.Size).Load32() != NewValue)
				Debug.Fatal();
		var tick = Scheduler.GetProcessorClockTicks(slot);
		var competitor = Interlocked.CompareExchange(ref competitors[slot], 0, 0);
		while (Scheduler.GetProcessorClockTicks(slot) - tick < 2 || Interlocked.CompareExchange(ref competitors[slot], 0, 0) == competitor)
			Native.Pause();
		if (Interlocked.Increment(ref completed) == count)
			Interlocked.Exchange(ref finished, 1);
	}

	private static void ValidateWakeupInterrupts()
	{
		while (Interlocked.CompareExchange(ref finished, 0, 0) == 0)
			Native.Pause();

		var count = workersBySlot.Length;
		for (var slot = 0; slot < count; slot++)
		{
			if (Interlocked.CompareExchange(ref workersBySlot[slot], 0, 0) != 1)
			{
				Debug.WriteLine("x64.SMP: worker missing processor slot: ", (ulong)slot);
				Debug.Fatal();
			}
		}

		for (var slot = 1; slot < count; slot++)
		{
			for (var round = 0; round < WakeupStressCount; round++)
			{
				var previousWakeups = LocalAPIC.GetWakeupInterruptCount(slot);
				if (!LocalAPIC.TrySendWakeup(slot))
				{
					Debug.WriteLine("x64.SMP: wakeup IPI stress send failed for slot: ", (ulong)slot);
					Debug.Fatal();
				}
				for (var attempt = 0; LocalAPIC.GetWakeupInterruptCount(slot) == previousWakeups; attempt++)
				{
					if (attempt >= 20000000)
					{
						Debug.WriteLine("x64.SMP: wakeup IPI stress timed out for slot: ", (ulong)slot);
						Debug.Fatal();
					}
					Native.Pause();
				}
				if (LocalAPIC.GetWakeupInterruptCount(slot) != previousWakeups + 1)
				{
					Debug.WriteLine("x64.SMP: wakeup IPI stress count mismatch for slot: ", (ulong)slot);
					Debug.Fatal();
				}
			}

			var tickFreeRoundTrip = false;
			for (var retry = 0; retry < 8 && !tickFreeRoundTrip; retry++)
			{
				var previousWakeups = LocalAPIC.GetWakeupInterruptCount(slot);
				var previousTicks = Scheduler.GetProcessorClockTicks(slot);
				if (!LocalAPIC.TrySendWakeup(slot))
				{
					Debug.WriteLine("x64.SMP: wakeup IPI send failed for slot: ", (ulong)slot);
					Debug.Fatal();
				}
				for (var attempt = 0; LocalAPIC.GetWakeupInterruptCount(slot) == previousWakeups; attempt++)
				{
					if (attempt >= 20000000)
					{
						Debug.WriteLine("x64.SMP: wakeup IPI timed out for slot: ", (ulong)slot);
						Debug.Fatal();
					}
					Native.Pause();
				}
				if (LocalAPIC.GetWakeupInterruptCount(slot) != previousWakeups + 1)
				{
					Debug.WriteLine("x64.SMP: wakeup IPI count mismatch for slot: ", (ulong)slot);
					Debug.Fatal();
				}
				tickFreeRoundTrip = Scheduler.GetProcessorClockTicks(slot) == previousTicks;
			}
			if (!tickFreeRoundTrip)
			{
				Debug.WriteLine("x64.SMP: wakeup IPI charged a scheduler tick for slot: ", (ulong)slot);
				Debug.Fatal();
			}
		}

		Debug.WriteLine("x64.SMP: scheduler, timers and shootdowns verified: ", (ulong)count);
		Debug.WriteLineM1("I", "smp", "validation.passed", "arch", "x64");
		Debug.WriteLineM1("I", "smp", "validation.processors", "count", (ulong)count);
	}

	private static void Competitor()
	{
		var slot = Platform.Scheduler.GetProcessorIndex();
		if (slot < 0 || slot >= competitors.Length)
			Debug.Fatal();
		while (Interlocked.CompareExchange(ref finished, 0, 0) == 0)
		{
			Interlocked.Increment(ref competitors[slot]);
			Platform.Scheduler.Yield();
		}
	}
}
