// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public struct AddressRange
{
	private readonly Pointer address;
	private readonly uint sizeLow;
	private readonly uint sizeHigh;

	public Pointer Address => address;

	public ulong Size => ((ulong)sizeHigh << 32) | sizeLow;

	public AddressRange(Pointer address, uint size)
	{
		this.address = address;
		sizeLow = size;
		sizeHigh = 0;
	}

	public AddressRange(uint address, uint size)
	{
		this.address = new Pointer(address);
		sizeLow = size;
		sizeHigh = 0;
	}

	public AddressRange(ulong address, uint size)
	{
		this.address = new Pointer((long)address);
		sizeLow = size;
		sizeHigh = 0;
	}

	public AddressRange(ulong address, ulong size)
	{
		this.address = new Pointer((long)address);
		sizeLow = (uint)size;
		sizeHigh = (uint)(size >> 32);
	}
}
