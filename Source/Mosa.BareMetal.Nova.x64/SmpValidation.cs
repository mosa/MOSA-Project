// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.BareMetal.Nova.x64;

internal static class SmpValidation
{
	private const uint OldValue = 0x13572468;
	private const uint NewValue = 0x24681357;
	private static Pointer aliases;
	private static Pointer replacement;
	private static int[] competitors;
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
	}

	private static void Worker()
	{
		var slot = Platform.Scheduler.GetProcessorIndex();
		var count = competitors.Length;
		if (slot < 0 || slot >= count)
			Debug.Fatal();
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
		{
			Interlocked.Exchange(ref finished, 1);
			Debug.WriteLineM1("I", "smp", "validation.passed", "arch", "x64");
			Debug.WriteLineM1("I", "smp", "validation.processors", "count", (ulong)count);
		}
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
