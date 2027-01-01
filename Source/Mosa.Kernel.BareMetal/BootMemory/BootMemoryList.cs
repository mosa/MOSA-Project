// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.BootMemory;

public struct BootMemoryList
{
	private readonly Pointer Pointer;
	private readonly uint capacity;

	public BootMemoryList(Pointer entry, uint size)
	{
		Pointer = entry;
		capacity = size < sizeof(uint) ? 0 : (size - sizeof(uint)) / BootMemoryMapEntry.EntrySize;
	}

	public uint Count
	{
		get => Pointer.Load32();
		set => Pointer.Store32(value);
	}

	public uint Capacity => capacity;

	public uint RemainingCapacity => Count >= capacity ? 0 : capacity - Count;

	public BootMemoryMapEntry GetBootMemoryMapEntry(uint index)
	{
		if (index >= capacity)
			Debug.Fatal();
		return new BootMemoryMapEntry(Pointer + sizeof(uint) + BootMemoryMapEntry.EntrySize * index);
	}
}
