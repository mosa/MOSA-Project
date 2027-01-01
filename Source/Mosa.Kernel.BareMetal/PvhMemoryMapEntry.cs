// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Describes one fixed-size PVH E820 memory-map entry.
/// </summary>
public readonly struct PvhMemoryMapEntry
{
	private readonly Pointer pointer;

	public ulong Address => pointer.Load64();

	public ulong Size => pointer.Load64(8);

	public uint Type => pointer.Load32(16);

	public uint Reserved => pointer.Load32(20);

	public bool IsEmpty => Address == 0 && Size == 0 && Type == 0 && Reserved == 0;

	public bool IsValid => Reserved == 0 && Size != 0 && Address <= ulong.MaxValue - Size;

	public PvhMemoryMapEntry(Pointer pointer)
	{
		this.pointer = pointer;
	}
}
