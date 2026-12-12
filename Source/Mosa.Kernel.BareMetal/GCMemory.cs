// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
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
		Debug.WriteLine("GCMemory:Setup()");

		var entry = BootPageAllocator.AllocatePage();
		Page.ClearPage(entry);

		HeapList = new GCHeapList(entry)
		{
			Count = 0
		};

		CurrentHeap = AllocateHeap(DefaultHeapSize);

		BootStatus.IsGCEnabled = true;

		Debug.WriteLine("GCMemory:Setup() [Exit]");
	}

	/// <summary>
	/// Gets a heap. Blocks within a heap are contiguous and can be walked with <see cref="GCObject.GetNextBlock"/>
	/// up to <see cref="GCHeap.Address"/> + <see cref="GCHeap.Used"/>.
	/// </summary>
	public static GCHeap GetHeap(uint index) => HeapList.GetHeapEntry(index);

	public static Pointer AllocateMemory(uint size)
	{
		Lock();

		var heapUsed = CurrentHeap.Used;

		if (heapUsed > CurrentHeap.Size || CurrentHeap.Address.IsNull || CurrentHeap.Size - heapUsed < size)
		{
			// The unused tail of the old heap is simply abandoned; Used already excludes it
			CurrentHeap = AllocateHeap(size > DefaultHeapSize ? size : DefaultHeapSize);
			heapUsed = 0;
		}

		var at = CurrentHeap.Address + heapUsed;
		CurrentHeap.Used = heapUsed + size;

		Unlock();

		return at;
	}

	private static void Lock()
	{
		while (Interlocked.CompareExchange(ref allocatorLock, 1, 0) != 0)
		{
		}
	}

	private static void Unlock()
	{
		Interlocked.CompareExchange(ref allocatorLock, 0, 1);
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
		heap.Size = size;
		heap.Used = 0;

		HeapList.Count++;

		Debug.WriteLine("+ Allocated New Heap: size = ", new Hex(size), " @ ", new Hex(heap.Address));

		return heap;
	}
}
