// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.DeviceSystem.PCI;

/// <summary>
/// Describes a PCI BAR.
/// </summary>
public class BaseAddress
{
	public AddressType Region { get; }

	public Pointer Address { get; }

	public uint Size { get; }

	public ulong Address64 { get; }

	public ulong Size64 { get; }

	public bool Is64Bit { get; }

	public bool IsUpper { get; }

	public bool IsAssigned => !IsUpper && (Address64 != 0 || Region == AddressType.PortIO);

	public bool IsLegacyRepresentable
	{
		get
		{
			if (!IsAssigned || Size64 == 0 || Size64 > uint.MaxValue)
				return false;
			var widthMask = Pointer.Size == 4 ? uint.MaxValue : ulong.MaxValue;
			return Address64 <= widthMask && Size64 - 1 <= widthMask - Address64;
		}
	}

	public bool Prefetchable { get; }

	public BaseAddress(AddressType region, Pointer address, uint size, bool prefetchable)
	{
		Region = region;
		Address = address;
		Address64 = address.ToUInt64();
		Size = size;
		Size64 = size;
		Prefetchable = prefetchable;
	}

	public BaseAddress(AddressType region, ulong address, ulong size, bool prefetchable, bool is64Bit, bool isUpper = false)
	{
		if (size == 0 && !isUpper)
			throw new System.ArgumentOutOfRangeException(nameof(size));
		if (isUpper && size != 0)
			throw new System.ArgumentOutOfRangeException(nameof(size));
		var widthMask = is64Bit ? ulong.MaxValue : uint.MaxValue;
		if (!isUpper && (address > widthMask || size - 1 > widthMask - address))
			throw new System.ArgumentOutOfRangeException(nameof(address), "PCI BAR address range overflows");
		Region = region;
		Address64 = address;
		Size64 = size;
		Address = new Pointer(address);
		Size = size > uint.MaxValue ? 0 : (uint)size;
		Is64Bit = is64Bit;
		IsUpper = isUpper;
		Prefetchable = prefetchable;
	}

	public override string ToString()
	{
		switch (Region)
		{
			case AddressType.PortIO: return "I/O Port at 0x" + Address.ToUInt32().ToString("X") + " [size=" + Size + "]";
			case AddressType.Memory:
				{
					if (Prefetchable)
						return "Memory at 0x" + Address.ToUInt32().ToString("X") + " [size=" + Size + "] (prefetchable)";

					return "Memory at 0x" + Address.ToUInt32().ToString("X") + " [size=" + Size + "] (non-prefetchable)";
				}
			case AddressType.Undefined:
			default: return string.Empty;
		}
	}
}
