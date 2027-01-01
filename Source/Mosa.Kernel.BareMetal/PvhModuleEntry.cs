// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Describes one fixed-size PVH module-list entry.
/// </summary>
public readonly struct PvhModuleEntry
{
	private readonly Pointer pointer;

	public ulong Address => pointer.Load64();

	public ulong Size => pointer.Load64(8);

	public ulong CommandLineAddress => pointer.Load64(16);

	public Pointer CommandLine => CommandLineAddress == 0 ? Pointer.Zero : new Pointer(CommandLineAddress);

	public ulong Reserved => pointer.Load64(24);

	public bool IsValid => Reserved == 0 && Size != 0 && BootPhysicalRange.IsValid(Address, Size) &&
		(CommandLineAddress == 0 || BootPhysicalRange.IsValid(CommandLineAddress, 1));

	public PvhModuleEntry(Pointer pointer)
	{
		this.pointer = pointer;
	}
}
