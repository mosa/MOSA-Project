// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal.GC;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

// The allocator must never park a thread while it holds the allocator lock, otherwise the collector could not allocate
[NoSafePoint]
[NoManagedAllocation]
public static class GCMemory
{
	private static uint DefaultHeapSize = 0x1000000u; // 16MB

	private static GCHeapList HeapList;
	private static GCHeap CurrentHeap;
	private static int allocatorLock;

	/// <summary>
	/// The number of heaps that have been allocated.
	/// </summary>
	public static uint HeapCount => HeapList.Count;

	public static void Setup()
	{
		Debug.WriteLineM1("D", "memory", "gc.setup.begin");

		var entry = BootPageAllocator.AllocatePage();
		Page.ClearPage(entry);

		HeapList = new GCHeapList(entry)
		{
			Count = 0
		};

		CurrentHeap = AllocateHeap(DefaultHeapSize);

		Debug.WriteLineM1("D", "memory", "gc.heap.created", "size", CurrentHeap.Size, "address", CurrentHeap.Address);
		BootStatus.IsGCEnabled = true;

		Debug.WriteLineM1("I", "memory", "gc.setup.complete");
	}

	/// <summary>
	/// Gets a heap. Blocks within a heap are contiguous and can be walked with <see cref="GCObject.GetNextBlock"/>
	/// up to <see cref="GCHeap.Address"/> + <see cref="GCHeap.Used"/>.
	/// </summary>
	public static GCHeap GetHeap(uint index) => HeapList.GetHeapEntry(index);

	public static Pointer AllocateMemory(uint size)
	{
		var state = Lock();
		try
		{
			var heapUsed = CurrentHeap.Used;

			if (heapUsed > CurrentHeap.Size || CurrentHeap.Address.IsNull || CurrentHeap.Size - heapUsed < size)
			{
				// The unused tail of the old heap is simply abandoned; Used already excludes it
				CurrentHeap = AllocateHeap(size > DefaultHeapSize ? size : DefaultHeapSize);
				heapUsed = 0;
			}

			var at = CurrentHeap.Address + heapUsed;
			// Fault in shared heap pages before another CPU can allocate from them.
			at.Clear(size);
			CurrentHeap.Used = heapUsed + size;
			return at;
		}
		finally
		{
			Unlock(state);
		}
	}

	private static uint Lock()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		while (Interlocked.CompareExchange(ref allocatorLock, 1, 0) != 0)
		{
			Platform.Interrupt.ServicePendingShootdown();
		}
		return state;
	}

	private static void Unlock(uint state)
	{
		Interlocked.Exchange(ref allocatorLock, 0);
		Platform.Interrupt.Restore(state);
	}

	private static GCHeap AllocateHeap(uint minimumSize)
	{
		if (HeapList.Count >= GCHeapList.MaximumHeaps)
		{
			Debug.Fatal(); // out of memory: the heap table is full
		}

		var heap = HeapList.GetHeapEntry(HeapList.Count);

		if (minimumSize > uint.MaxValue - (Page.Size - 1))
			Debug.Fatal();

		var size = (minimumSize + Page.Size - 1) & ~(Page.Size - 1);

		heap.Address = VirtualPageAllocator.ReservePages(size / Page.Size);
		if (Platform.GetPlatformArchitecture() == PlatformArchitecture.X64)
			VirtualPageAllocator.AllocatePages(heap.Address, size / Page.Size);
		heap.Size = size;
		heap.Used = 0;

		HeapList.Count++;

		return heap;
	}
}
