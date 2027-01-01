// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.RISCV64;

/// <summary>
/// Defines the initial BSS allocation shared by the boot linker and runtime allocator.
/// </summary>
public static class InitialLayout
{
	public const string HeapSymbol = "$RISCV64$InitialHeap";
	public const string BootInfoSymbol = "$RISCV64$BootInfo";
	public const uint HeapSize = 0x2000000;
	public const uint HeapAlignment = 16;
	public const ulong RamAddress = 0x80000000;
	public const ulong RamSize = 0x08000000;
	public const ulong RamEnd = RamAddress + RamSize;
	public const ulong KernelReservedEnd = 0x83000000;
	public const ulong InitialGCSize = 0x02000000;
	public const ulong InitialStackAddress = RamEnd;
	public const ulong BootStackSize = 0x00010000;
	public const ulong BootReservedSize = 0x00100000;
	public const ulong BootReservedAddress = RamEnd - BootReservedSize;
	public const string TrapStackSymbol = "$RISCV64$TrapStack";
	public const uint TrapStackSize = 0x10000;
	public const uint TrapStackAlignment = 16;
}
