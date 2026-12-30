// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
internal static class TlbShootdown
{
	internal const uint Vector = InterruptVector.TlbShootdown;
	private const int PollLimit = 10000000;
	private const int Online = 1;
	private const int Revoked = 2;
	private static int initialized;
	private static int generation;
	private static int sequence;
	private static int[] apicIds;
	private static int[] online;
	private static int[] acknowledged;
	private static long address;
	private static Pointer apicMapping;

	internal static TlbShootdownCounters Counters { get; private set; }

	internal static void Initialize(int[] processorIds, Pointer mapping, ulong physical, ulong pat, byte memoryType)
	{
		if (processorIds == null || processorIds.Length < 2 || processorIds.Length > 255 || online != null)
			Debug.Fatal();
		var ids = new int[processorIds.Length];
		for (var index = 0; index < ids.Length; index++)
		{
			if (processorIds[index] < 0 || processorIds[index] >= 255)
				Debug.Fatal();
			for (var previous = 0; previous < index; previous++)
				if (processorIds[index] == ids[previous])
					Debug.Fatal();
			ids[index] = processorIds[index];
		}
		var processors = new int[ids.Length];
		var acknowledgements = new int[ids.Length];
		var counters = new TlbShootdownCounters(ids.Length);
		var state = PageTable.LockMappings();
		try
		{
			if (online != null || (mapping.Load32(0x20) >> 24) != (uint)ids[0] || (Native.GetCR4() & (1UL << 17)) != 0 ||
				!PageTable.IsSmpApicMappingValid(physical, pat, memoryType, mapping))
			{
				Debug.WriteLineM1("E", "memory", "x64_tlb.apic_unavailable_or_pcid_enabled");
				Debug.Fatal();
			}
			apicIds = ids;
			acknowledged = acknowledgements;
			Counters = counters;
			apicMapping = mapping;
			processors[0] = 1;
			online = processors;
			Interlocked.Exchange(ref initialized, 1);
		}
		finally
		{
			PageTable.UnlockMappings(state);
		}
	}

	internal static bool RegisterProcessor()
	{
		var state = PageTable.LockMappings();
		try
		{
			if (Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
				Debug.Fatal();
			var slot = GetProcessorIndex();
			if (slot <= 0 || slot >= online.Length)
				Debug.Fatal();
			var status = Interlocked.CompareExchange(ref online[slot], 0, 0);
			if (status == Revoked)
				return false;
			if (status != 0)
				Debug.Fatal();
			FlushAll();
			Interlocked.Exchange(ref online[slot], Online);
			return true;
		}
		finally
		{
			PageTable.UnlockMappings(state);
		}
	}

	internal static bool IsProcessorRevoked(int slot) => Interlocked.CompareExchange(ref online[slot], 0, 0) == Revoked;

	internal static void RevokeProcessor(int slot)
	{
		var state = PageTable.LockMappings();
		try
		{
			if (Interlocked.CompareExchange(ref initialized, 0, 0) == 0 || slot <= 0 || slot >= online.Length)
				Debug.Fatal();
			Interlocked.Exchange(ref online[slot], Revoked);
		}
		finally
		{
			PageTable.UnlockMappings(state);
		}
	}

	// The mapping lock serializes updates, registration, and acknowledgement.
	internal static void Invalidate(ulong virtualAddress) => Invalidate(virtualAddress, TlbShootdownOperation.Other);

	internal static void Invalidate(ulong virtualAddress, TlbShootdownOperation operation)
	{
		Native.Invlpg(virtualAddress);
		if (Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
			return;
		var processors = online;
		var current = GetProcessorIndex();
		if (current < 0 || current >= processors.Length || Interlocked.CompareExchange(ref processors[current], 0, 0) != Online)
		{
			Debug.WriteLineM1("E", "memory", "x64_tlb.initiator_unregistered");
			Debug.Fatal();
		}

		Counters.RecordRequest(current, operation);
		Counters.RecordAcknowledgement(current, operation);
		var next = unchecked(sequence + 1);
		if (next == 0)
			next = 1;
		sequence = next;
		for (var slot = 0; slot < processors.Length; slot++)
			Interlocked.Exchange(ref acknowledged[slot], 0);
		Interlocked.Exchange(ref address, unchecked((long)virtualAddress));
		Interlocked.Exchange(ref generation, next);
		for (var slot = 0; slot < processors.Length; slot++)
		{
			if (slot == current || Interlocked.CompareExchange(ref processors[slot], 0, 0) != Online)
				continue;
			if (!LocalAPIC.TrySendShootdown(apicMapping, (byte)apicIds[slot]))
			{
				Debug.WriteLineM1("E", "memory", "x64_tlb.ipi_failed");
				Debug.Fatal();
			}
			Counters.RecordRequest(slot, operation);
		}
		for (var slot = 0; slot < processors.Length; slot++)
		{
			if (slot == current || Interlocked.CompareExchange(ref processors[slot], 0, 0) != Online)
				continue;
			for (var attempt = 0; Interlocked.CompareExchange(ref acknowledged[slot], 0, 0) != next; attempt++)
			{
				if (attempt == PollLimit)
				{
					Debug.WriteLineM1("E", "memory", "x64_tlb.acknowledgement_timeout");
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
		if (currentGeneration == 0 || Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
			return;
		var processors = online;
		var slot = GetProcessorIndex();
		if (slot < 0 || slot >= processors.Length || Interlocked.CompareExchange(ref processors[slot], 0, 0) != Online ||
			Interlocked.CompareExchange(ref acknowledged[slot], 0, 0) == currentGeneration)
			return;
		Native.Invlpg(unchecked((ulong)Interlocked.CompareExchange(ref address, 0, 0)));
		Interlocked.Exchange(ref acknowledged[slot], currentGeneration);
	}

	internal static void HandleInterrupt()
	{
		if (Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
		{
			Debug.WriteLineM1("E", "memory", "x64_tlb.interrupt_unexpected");
			Debug.Fatal();
		}
		ServicePending();
		apicMapping.Store32(0xB0, 0);
	}

	private static int GetProcessorIndex() => ApStartup.GetProcessorIndex();

	private static void FlushAll()
	{
		var cr4 = Native.GetCR4();
		if ((cr4 & (1UL << 17)) != 0)
		{
			Debug.WriteLineM1("E", "memory", "x64_tlb.pcid_unsupported");
			Debug.Fatal();
		}
		if ((cr4 & (1UL << 7)) != 0)
		{
			Native.SetCR4(cr4 & ~(1UL << 7));
			Native.SetCR4(cr4);
		}
		else
			Native.SetCR3(Native.GetCR3());
	}
}
