// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.MultibootSpecification;

/// <summary>
/// Describes one variable-sized Multiboot v1 memory-map entry.
/// </summary>
public readonly struct MultibootV1MemoryMapEntry
{
	private readonly Pointer pointer;
	private readonly uint size;

	public ulong BaseAddress => pointer.Load64();

	public ulong Length => pointer.Load64(8);

	public uint Type => pointer.Load32(16);

	public uint Size => size;

	public MultibootV1MemoryMapEntry(Pointer pointer, uint size)
	{
		if (size < 20)
			throw new System.ArgumentOutOfRangeException(nameof(size));

		this.pointer = pointer;
		this.size = size;
	}
}
