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
	private static int initialized;
	private static int generation;
	private static int sequence;
	private static int[] apicIds;
	private static int[] online;
	private static int[] acknowledged;
	private static long address;
	private static Pointer apicMapping;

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
		var state = PageTable.LockMappings();
		try
		{
			if (online != null || GetCurrentApicId() != ids[0] || (Native.GetCR4() & (1UL << 17)) != 0 ||
				!PageTable.IsSmpApicMappingValid(physical, pat, memoryType, mapping))
			{
				Debug.WriteLine("x64.TLB: audited APIC attachment unavailable or PCID enabled");
				Debug.Fatal();
			}
			apicIds = ids;
			acknowledged = acknowledgements;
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

	internal static void RegisterProcessor()
	{
		var state = PageTable.LockMappings();
		try
		{
			if (Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
				Debug.Fatal();
			var slot = GetProcessorIndex();
			if (slot <= 0 || slot >= online.Length || Interlocked.CompareExchange(ref online[slot], 0, 0) != 0)
				Debug.Fatal();
			FlushAll();
			Interlocked.Exchange(ref online[slot], 1);
		}
		finally
		{
			PageTable.UnlockMappings(state);
		}
	}

	// The mapping lock serializes updates, registration, and acknowledgement.
	internal static void Invalidate(ulong virtualAddress)
	{
		Native.Invlpg(virtualAddress);
		if (Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
			return;
		var processors = online;
		var current = GetProcessorIndex();
		if (current < 0 || current >= processors.Length || Interlocked.CompareExchange(ref processors[current], 0, 0) == 0)
		{
			Debug.WriteLine("x64.TLB: unregistered initiating processor");
			Debug.Fatal();
		}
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
			if (slot == current || Interlocked.CompareExchange(ref processors[slot], 0, 0) == 0)
				continue;
			if (!LocalAPIC.TrySendShootdown(apicMapping, (byte)apicIds[slot]))
			{
				Debug.WriteLine("x64.TLB: IPI delivery failed");
				Debug.Fatal();
			}
		}
		for (var slot = 0; slot < processors.Length; slot++)
		{
			if (slot == current || Interlocked.CompareExchange(ref processors[slot], 0, 0) == 0)
				continue;
			for (var attempt = 0; Interlocked.CompareExchange(ref acknowledged[slot], 0, 0) != next; attempt++)
			{
				if (attempt == PollLimit)
				{
					Debug.WriteLine("x64.TLB: acknowledgement timed out");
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
		if (currentGeneration == 0 || Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
			return;
		var processors = online;
		var slot = GetProcessorIndex();
		if (slot < 0 || slot >= processors.Length || Interlocked.CompareExchange(ref processors[slot], 0, 0) == 0 ||
			Interlocked.CompareExchange(ref acknowledged[slot], 0, 0) == currentGeneration)
			return;
		Native.Invlpg(unchecked((ulong)Interlocked.CompareExchange(ref address, 0, 0)));
		Interlocked.Exchange(ref acknowledged[slot], currentGeneration);
	}

	internal static void HandleInterrupt()
	{
		if (Interlocked.CompareExchange(ref initialized, 0, 0) == 0)
		{
			Debug.WriteLine("x64.TLB: unexpected shootdown interrupt");
			Debug.Fatal();
		}
		ServicePending();
		apicMapping.Store32(0xB0, 0);
	}

	private static int GetCurrentApicId() => (int)((Native.CpuIdRBX(1, 0) >> 24) & 0xFF);

	private static int GetProcessorIndex()
	{
		var id = GetCurrentApicId();
		for (var slot = 0; slot < apicIds.Length; slot++)
			if (apicIds[slot] == id)
				return slot;
		return -1;
	}

	private static void FlushAll()
	{
		var cr4 = Native.GetCR4();
		if ((cr4 & (1UL << 17)) != 0)
		{
			Debug.WriteLine("x64.TLB: PCID is not supported");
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
