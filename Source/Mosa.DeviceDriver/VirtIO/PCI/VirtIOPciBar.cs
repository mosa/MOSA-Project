// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO.PCI;

public enum VirtIOPciBarKind : byte
{
	IO,
	Memory32,
	Memory64
}

/// <summary>
/// A decoded PCI BAR. Size is 64-bit so large memory BARs are not truncated.
/// </summary>
public sealed class VirtIOPciBar
{
	public VirtIOPciBarKind Kind { get; }

	public ulong Address { get; }

	public ulong Size { get; }

	public bool Prefetchable { get; }

	public bool IsUpper { get; }

	public bool IsAssigned => !IsUpper && (Address != 0 || Kind == VirtIOPciBarKind.IO);

	public VirtIOPciBar(VirtIOPciBarKind kind, ulong address, ulong size, bool prefetchable = false, bool isUpper = false)
	{
		if (!isUpper && size == 0)
			throw new ArgumentOutOfRangeException(nameof(size));
		if (isUpper && size != 0)
			throw new ArgumentOutOfRangeException(nameof(size));
		var widthMask = kind == VirtIOPciBarKind.Memory64 ? ulong.MaxValue : uint.MaxValue;
		if (!isUpper && (address > widthMask || size - 1 > widthMask - address))
			throw new ArgumentOutOfRangeException(nameof(address), "PCI BAR address range overflows");
		Kind = kind;
		Address = address;
		Size = size;
		Prefetchable = prefetchable;
		IsUpper = isUpper;
	}
}
