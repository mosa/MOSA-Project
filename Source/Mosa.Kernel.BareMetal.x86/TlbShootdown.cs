// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

[NoSafePoint]
internal static class TlbShootdown
{
	private const int PollLimit = 10000000;
	private const int Online = 1;
	private const int Revoked = 2;

	// The gate covers page-table updates, request completion, and AP registration.
	private static int gate;

	private static int generation;
	private static int sequence;
	private static int[] online;
	private static int[] acknowledged;

	internal static TlbShootdownCounters Counters { get; private set; }

	internal static void Initialize(int processors)
	{
		if (processors < 1 || online != null)
			Debug.Fatal();
		online = new int[processors];
		acknowledged = new int[processors];
		Counters = new TlbShootdownCounters(processors);
		Interlocked.Exchange(ref online[0], Online);
	}

	internal static bool RegisterProcessor()
	{
		var slot = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		if (online == null || slot <= 0 || slot >= online.Length)
			Debug.Fatal();
		var status = Interlocked.CompareExchange(ref online[slot], 0, 0);
		if (status == Revoked)
			return false;
		if (status != 0)
			Debug.Fatal();
		Native.SetCR3(Native.GetCR3());
		Interlocked.Exchange(ref online[slot], Online);
		return true;
	}

	internal static bool IsProcessorRevoked(int slot) => Interlocked.CompareExchange(ref online[slot], 0, 0) == Revoked;

	internal static void RevokeProcessor(int slot)
	{
		var state = Enter();
		try
		{
			if (online == null || slot <= 0 || slot >= online.Length)
				Debug.Fatal();
			Interlocked.Exchange(ref online[slot], Revoked);
		}
		finally
		{
			Exit(state);
		}
	}

	internal static int MappingLockOwner => Interlocked.CompareExchange(ref gate, 0, 0);

	internal static int MappingLockOwnerSlot(int owner) => owner - 1;

	internal static void ReportMappingLockTimeout(int owner)
	{
		var slot = MappingLockOwnerSlot(owner);
		var apicId = slot == 0 ? ProcessorTopology.BootstrapApicId : uint.MaxValue;
		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			if (slot > 0 && ProcessorTopology.GetSchedulerSlot(index) == slot)
			{
				apicId = ProcessorTopology.GetApicId(index);
				break;
			}
		}
		Debug.WriteLineM1("E", "memory", "x86_page_table.lock_timeout", "holder_slot", (ulong)(uint)slot, "holder_apic_id", apicId);
	}

	internal static uint Enter()
	{
		var state = InterruptState.SaveAndDisable();
		var slot = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		var owner = slot >= 0 && slot < 256 ? slot + 1 : 257;
		for (var attempt = 0; ; attempt++)
		{
			var holder = Interlocked.CompareExchange(ref gate, owner, 0);
			if (holder == 0)
				break;
			// A contending initiator cannot take the IPI while its interrupts are disabled.
			ServicePending();
			if (attempt == PollLimit)
			{
				ReportMappingLockTimeout(holder);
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

	internal static void Invalidate() => Invalidate(TlbShootdownOperation.Other);

	internal static void Invalidate(TlbShootdownOperation operation)
	{
		Native.SetCR3(Native.GetCR3());
		if (online == null)
			return;

		var current = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		if (current < 0 || current >= online.Length || Interlocked.CompareExchange(ref online[current], 0, 0) != Online)
		{
			Debug.WriteLineM1("E", "memory", "x86_tlb.initiator_unregistered");
			Debug.Fatal();
		}

		Counters.RecordRequest(current, operation);
		Counters.RecordAcknowledgement(current, operation);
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
				slot == current || Interlocked.CompareExchange(ref online[slot], 0, 0) != Online)
				continue;
			if (!ProcessorTopology.IsEnabled(index) || ProcessorTopology.IsX2Apic(index) || id >= byte.MaxValue || !LocalAPIC.TrySendShootdown((byte)id))
			{
				Debug.WriteLineM1("E", "memory", "x86_tlb.ipi_failed");
				Debug.Fatal();
			}
			Counters.RecordRequest(slot, operation);
		}

		for (var slot = 0; slot < online.Length; slot++)
		{
			if (slot == current || Interlocked.CompareExchange(ref online[slot], 0, 0) != Online)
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
			Counters.RecordAcknowledgement(slot, operation);
		}
		Interlocked.Exchange(ref generation, 0);
	}

	internal static void ServicePending()
	{
		var currentGeneration = Interlocked.CompareExchange(ref generation, 0, 0);
		if (currentGeneration == 0 || online == null)
			return;
		var slot = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		if (slot < 0 || slot >= online.Length || Interlocked.CompareExchange(ref online[slot], 0, 0) != Online ||
			Interlocked.CompareExchange(ref acknowledged[slot], 0, 0) == currentGeneration)
			return;
		Native.SetCR3(Native.GetCR3());
		Interlocked.Exchange(ref acknowledged[slot], currentGeneration);
	}
}
