// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

[NoSafePoint]
internal static class TlbShootdown
{
	private const int PollLimit = 10000000;
	// The gate covers page-table updates, request completion, and AP registration.
	private static int gate;
	private static int generation;
	private static int sequence;
	private static int[] online;
	private static int[] acknowledged;

	internal static void Initialize(int processors)
	{
		if (processors < 1 || online != null)
			Debug.Fatal();
		online = new int[processors];
		acknowledged = new int[processors];
		Interlocked.Exchange(ref online[0], 1);
	}

	internal static void RegisterProcessor()
	{
		var slot = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		if (online == null || slot <= 0 || slot >= online.Length || Interlocked.CompareExchange(ref online[slot], 0, 0) != 0)
			Debug.Fatal();
		Native.SetCR3(Native.GetCR3());
		Interlocked.Exchange(ref online[slot], 1);
	}

	internal static uint Enter()
	{
		var state = InterruptState.SaveAndDisable();
		for (var attempt = 0; Interlocked.CompareExchange(ref gate, 1, 0) != 0; attempt++)
		{
			// A contending initiator cannot take the IPI while its interrupts are disabled.
			ServicePending();
			if (attempt == PollLimit)
			{
				Debug.WriteLineM1("E", "memory", "x86_tlb.serialization_timeout");
				Debug.Fatal();
			}
			Native.Pause();
		}
		return state;
	}

	internal static void Exit(uint state)
	{
		Interlocked.Exchange(ref gate, 0);
		InterruptState.Restore(state);
	}

	internal static void Invalidate()
	{
		Native.SetCR3(Native.GetCR3());
		if (online == null)
			return;

		var current = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		if (current < 0 || current >= online.Length || Interlocked.CompareExchange(ref online[current], 0, 0) == 0)
		{
			Debug.WriteLineM1("E", "memory", "x86_tlb.initiator_unregistered");
			Debug.Fatal();
		}

		var next = unchecked(sequence + 1);
		if (next == 0)
			next = 1;
		sequence = next;
		for (var slot = 0; slot < online.Length; slot++)
			Interlocked.Exchange(ref acknowledged[slot], 0);
		// Publish the PTE update before any target can acknowledge this generation.
		Interlocked.Exchange(ref generation, next);

		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			var id = ProcessorTopology.GetApicId(index);
			var slot = id == ProcessorTopology.BootstrapApicId ? 0 : ProcessorTopology.GetSchedulerSlot(index);
			if ((id != ProcessorTopology.BootstrapApicId && slot == 0) || slot < 0 || slot >= online.Length ||
				slot == current || Interlocked.CompareExchange(ref online[slot], 0, 0) == 0)
				continue;
			if (!ProcessorTopology.IsEnabled(index) || ProcessorTopology.IsX2Apic(index) || id >= byte.MaxValue || !LocalAPIC.TrySendShootdown((byte)id))
			{
				Debug.WriteLineM1("E", "memory", "x86_tlb.ipi_failed");
				Debug.Fatal();
			}
		}

		for (var slot = 0; slot < online.Length; slot++)
		{
			if (slot == current || Interlocked.CompareExchange(ref online[slot], 0, 0) == 0)
				continue;
			for (var attempt = 0; Interlocked.CompareExchange(ref acknowledged[slot], 0, 0) != next; attempt++)
			{
				if (attempt == PollLimit)
				{
					Debug.WriteLineM1("E", "memory", "x86_tlb.acknowledgement_timeout");
					Debug.Fatal();
				}
				Native.Pause();
			}
		}
		Interlocked.Exchange(ref generation, 0);
	}

	internal static void ServicePending()
	{
		var currentGeneration = Interlocked.CompareExchange(ref generation, 0, 0);
		if (currentGeneration == 0 || online == null)
			return;
		var slot = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		if (slot < 0 || slot >= online.Length || Interlocked.CompareExchange(ref online[slot], 0, 0) == 0 ||
			Interlocked.CompareExchange(ref acknowledged[slot], 0, 0) == currentGeneration)
			return;
		Native.SetCR3(Native.GetCR3());
		Interlocked.Exchange(ref acknowledged[slot], currentGeneration);
	}
}
