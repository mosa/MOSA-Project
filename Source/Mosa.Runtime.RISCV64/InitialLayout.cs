// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.RISCV64;

/// <summary>
/// Defines the initial BSS allocation shared by the boot linker and runtime allocator.
/// </summary>
public static class InitialLayout
{
	public const string HeapSymbol = "$RISCV64$InitialHeap";
	public const uint HeapSize = 0x2000000;
	public const uint HeapAlignment = 16;
}
