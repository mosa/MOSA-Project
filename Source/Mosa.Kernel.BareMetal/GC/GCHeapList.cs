// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.GC;

public struct GCHeapList
{
	private readonly Pointer Pointer;

	// Address, Size and Used
	private static uint EntrySize => (uint)Pointer.Size + sizeof(uint) * 2;

	/// <summary>
	/// The heap table occupies a single page.
	/// </summary>
	public static uint MaximumHeaps => (Page.Size - sizeof(uint)) / EntrySize;

	public GCHeapList(Pointer entry) => Pointer = entry;

	public uint Count
	{
		get => Pointer.Load32();
		set => Pointer.Store32(value);
	}

	public GCHeap GetHeapEntry(uint index)
	{
		return new GCHeap(Pointer + sizeof(uint) + EntrySize * index);
	}
}