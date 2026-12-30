// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal.VirtualMemory;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class VirtualMemoryAllocator
{
	private const uint DefaultHeapSize = 0x1000000u; // 16MB

	private static MemoryHeapList HeapList;
	private static MemoryHeap CurrentHeap;
	private static int allocatorLock;

	#region Public API

	public static void Setup()
	{
		Debug.WriteLineM1("D", "memory", "virtual_allocator.setup.begin");

		var entry = BootPageAllocator.AllocatePage();
		Page.ClearPage(entry);

		HeapList = new MemoryHeapList(entry)
		{
			Count = 0
		};

		CurrentHeap = AllocateHeap(DefaultHeapSize);
		Debug.WriteLineM1("D", "memory", "virtual_heap.created", "size", CurrentHeap.Size, "address", CurrentHeap.Address);

		Debug.WriteLineM1("I", "memory", "virtual_allocator.setup.complete");
	}

	public static ConstrainedPointer AllocateMemory(uint size, uint alignment = 1)
	{
		if (alignment == 0)
			alignment = 1;

		const uint headerSize = sizeof(uint);
		if (alignment > Page.Size || (alignment & (alignment - 1)) != 0 ||
			size > uint.MaxValue - headerSize - (alignment - 1))
		{
			Debug.WriteLineM1("E", "memory", "virtual_allocation.invalid", "size", size, "alignment", alignment);
			Debug.Fatal();
		}

		var requiredSize = size + headerSize + alignment - 1;
		var state = Platform.Interrupt.SaveAndDisable();
		var createdHeapAddress = Pointer.Zero;
		var createdHeapSize = 0u;
		Pointer at;
		while (Interlocked.CompareExchange(ref allocatorLock, 1, 0) != 0)
		{
			Platform.Interrupt.ServicePendingShootdown();
		}
		try
		{
			var heapUsed = CurrentHeap.Used;
			if (CurrentHeap.Address.IsNull || heapUsed > CurrentHeap.Size || CurrentHeap.Size - heapUsed < requiredSize)
			{
				CurrentHeap = AllocateHeap(requiredSize);
				createdHeapAddress = CurrentHeap.Address;
				createdHeapSize = CurrentHeap.Size;
				heapUsed = 0;
			}

			var offset = (heapUsed + headerSize + alignment - 1) & ~(alignment - 1);
			at = CurrentHeap.Address + offset;
			// Initialize backing pages before another CPU allocates from the same heap.
			at.Clear(size);
			(at - headerSize).Store32(0, size);
			CurrentHeap.Used = offset + size;
		}
		finally
		{
			Interlocked.Exchange(ref allocatorLock, 0);
			Platform.Interrupt.Restore(state);
		}

		if (!createdHeapAddress.IsNull)
			Debug.WriteLineM1("D", "memory", "virtual_heap.created", "size", createdHeapSize, "address", createdHeapAddress);
		Debug.WriteLineM1("D", "memory", "virtual_allocation.completed", "size", size, "address", at);
		return new ConstrainedPointer(at, size);
	}

	#endregion Public API

	private static MemoryHeap AllocateHeap(uint minimumSize)
	{
		if (HeapList.Count >= MemoryHeapList.MaximumHeaps)
		{
			Debug.WriteLineM1("E", "memory", "virtual_heap_table.exhausted", "count", HeapList.Count);
			Debug.Fatal();
		}

		if (minimumSize > uint.MaxValue - (Page.Size - 1))
		{
			Debug.WriteLineM1("E", "memory", "virtual_heap.size_overflow", "minimum_size", minimumSize);
			Debug.Fatal();
		}

		var heap = HeapList.GetHeapEntry(HeapList.Count);
		var size = minimumSize > DefaultHeapSize ? (minimumSize + Page.Size - 1) & ~(Page.Size - 1) : DefaultHeapSize;

		heap.Address = VirtualPageAllocator.ReservePages(size / Page.Size);
		if (Platform.GetPlatformArchitecture() == PlatformArchitecture.X64)
			VirtualPageAllocator.AllocatePages(heap.Address, size / Page.Size);
		heap.Size = size;
		heap.Used = 0;
		HeapList.Count++;

		return heap;
	}
}
