// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.GC;

/// <summary>
/// Reads the compiler-emitted table of static GC roots.
/// Layout: count, then (address, kind) pairs of native words. Kind is 1 for an object reference, 0 for a managed pointer.
/// </summary>
[NoSafePoint]
[NoManagedAllocation]
public static class GCStaticRoots
{
	private static Pointer Table => Intrinsic.GetStaticRootTable();

	public static uint Count => Table.Load32();

	/// <summary>
	/// The address of the static slot that holds the reference.
	/// </summary>
	public static Pointer GetAddress(uint index) => Table.LoadPointer(Pointer.Size + (int)index * Pointer.Size * 2);

	public static bool IsObject(uint index) => Table.LoadPointer(Pointer.Size * 2 + (int)index * Pointer.Size * 2).ToUInt32() != 0;

	/// <summary>
	/// The reference currently stored in the root slot.
	/// </summary>
	public static Pointer GetValue(uint index) => GetAddress(index).LoadPointer();
}
