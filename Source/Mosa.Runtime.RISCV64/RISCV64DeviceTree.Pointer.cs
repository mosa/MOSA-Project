// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Runtime.RISCV64;

public static partial class RISCV64DeviceTree
{
	public static bool TryParse(Pointer tree, ulong maximumSize, out RISCV64PlatformInventory inventory) =>
		TryParse(tree, maximumSize, 0, out inventory);

	public static bool TryParse(Pointer tree, ulong maximumSize, ulong bootHartId, out RISCV64PlatformInventory inventory) =>
		TryParse(new RISCV64PointerDeviceTreeReader(tree), tree.IsNull ? 0 : maximumSize, bootHartId, out inventory);
}

/// <summary>Pointer-backed device-tree reader for bare-metal firmware data.</summary>
public readonly struct RISCV64PointerDeviceTreeReader : IRISCV64DeviceTreeReader
{
	private readonly Pointer tree;

	public RISCV64PointerDeviceTreeReader(Pointer tree) => this.tree = tree;

	public byte Read8(uint offset) => tree.Load8(offset);
}
