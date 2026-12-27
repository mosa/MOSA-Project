// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.PCI;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Reads and sizes conventional PCI BARs without narrowing 64-bit values.
/// The caller must serialize this probing against other PCI configuration access.
/// </summary>
public static class VirtIOPciBarDecoder
{
	public static VirtIOPciBar[] Decode(IVirtIOPciConfigurationSpace configuration)
	{
		if (configuration == null)
			throw new ArgumentNullException(nameof(configuration));

		int barCount;
		switch ((PCIHeaderType)(configuration.Read8(PCIConfigurationHeader.HeaderType) & PCIConfigurationHeader.HeaderTypeLayoutMask))
		{
			case PCIHeaderType.Endpoint: barCount = 6; break;
			case PCIHeaderType.PciToPciBridge: barCount = 2; break;
			case PCIHeaderType.CardBusBridge: barCount = 1; break;
			default: throw new InvalidOperationException("Unsupported PCI header type");
		}
		var addresses = new uint[barCount];
		var masks = new uint[barCount];
		for (var index = 0; index < barCount; index++)
			addresses[index] = configuration.Read32((uint)PCIConfigurationHeader.BaseAddressRegisterBase + (uint)index * 4);
		var command = configuration.Read16(PCIConfigurationHeader.CommandRegister);
		try
		{
			var addressDecodingCommands = (ushort)(PCICommand.IOSpaceEnable | PCICommand.MemorySpaceEnable | PCICommand.BusMasterFunctionEnable);
			configuration.Write16(PCIConfigurationHeader.CommandRegister, (ushort)(command & ~addressDecodingCommands));
			for (var index = 0; index < barCount; index++)
				configuration.Write32((uint)PCIConfigurationHeader.BaseAddressRegisterBase + (uint)index * 4, uint.MaxValue);
			for (var index = 0; index < barCount; index++)
				masks[index] = configuration.Read32((uint)PCIConfigurationHeader.BaseAddressRegisterBase + (uint)index * 4);
		}
		finally
		{
			Exception firstError = null;
			for (var index = 0; index < barCount; index++)
			{
				try
				{
					configuration.Write32((uint)PCIConfigurationHeader.BaseAddressRegisterBase + (uint)index * 4, addresses[index]);
				}
				catch (Exception exception)
				{
					if (firstError == null)
						firstError = exception;
				}
			}
			try
			{
				configuration.Write16(PCIConfigurationHeader.CommandRegister, command);
			}
			catch (Exception exception)
			{
				if (firstError == null)
					firstError = exception;
			}
			if (firstError != null)
				throw firstError;
		}

		var bars = new VirtIOPciBar[6];
		for (var index = 0; index < barCount; index++)
		{
			if (addresses[index] == 0 && masks[index] == 0)
				continue;
			if (addresses[index] == uint.MaxValue || masks[index] == uint.MaxValue)
				throw new InvalidOperationException("PCI BAR value or sizing mask is invalid");
			if (IsIOAddress(addresses[index]))
			{
				bars[index] = DecodeIO(addresses[index], masks[index]);
				continue;
			}

			var prefetchable = (addresses[index] & PCIBaseAddressRegister.PrefetchableMask) != 0;
			var type = (addresses[index] & PCIBaseAddressRegister.MemoryTypeMask) >> 1;
			if (type == (PCIBaseAddressRegister.MemoryType32 >> 1) || type == (PCIBaseAddressRegister.MemoryTypeBelow1MiB >> 1))
			{
				bars[index] = DecodeMemory32(addresses[index], masks[index], prefetchable);
				continue;
			}
			if (type != (PCIBaseAddressRegister.MemoryType64 >> 1))
				throw new InvalidOperationException("Reserved PCI memory BAR type");
			if (index + 1 >= barCount)
				throw new InvalidOperationException("A 64-bit PCI BAR requires an upper BAR");

			var address = (addresses[index] & PCIBaseAddressRegister.MemoryAddressMask) | (ulong)addresses[index + 1] << 32;
			var size = Get64BitSize(masks[index], masks[index + 1]);
			ValidateAddressRange(address, size, ulong.MaxValue);
			bars[index] = new VirtIOPciBar(VirtIOPciBarKind.Memory64, address, size, prefetchable);
			bars[index + 1] = new VirtIOPciBar(VirtIOPciBarKind.Memory64, (ulong)addresses[index + 1] << 32, 0, prefetchable, true);
			index++;
		}

		return bars;
	}

	private static bool IsIOAddress(uint value) => (value & PCIBaseAddressRegister.AddressSpaceMask) == PCIBaseAddressRegister.IOAddressSpace;

	private static VirtIOPciBar DecodeIO(uint address, uint mask)
	{
		if (mask == uint.MaxValue)
			throw new InvalidOperationException("PCI BAR sizing mask is invalid");
		var sizeMask = mask & PCIBaseAddressRegister.IOAddressMask;
		var widthMask = (sizeMask & 0xFFFF0000u) == 0 ? ushort.MaxValue : uint.MaxValue;
		var size = GetSize(sizeMask, widthMask);
		var baseAddress = (ulong)(address & PCIBaseAddressRegister.IOAddressMask);
		ValidateAddressRange(baseAddress, size, widthMask);
		return new VirtIOPciBar(VirtIOPciBarKind.IO, baseAddress, size);
	}

	private static VirtIOPciBar DecodeMemory32(uint address, uint mask, bool prefetchable)
	{
		if (mask == uint.MaxValue)
			throw new InvalidOperationException("PCI BAR sizing mask is invalid");
		var size = GetSize(mask & PCIBaseAddressRegister.MemoryAddressMask, uint.MaxValue);
		var baseAddress = (ulong)(address & PCIBaseAddressRegister.MemoryAddressMask);
		ValidateAddressRange(baseAddress, size, uint.MaxValue);
		return new VirtIOPciBar(VirtIOPciBarKind.Memory32, baseAddress, size, prefetchable);
	}

	private static ulong Get64BitSize(uint lowMask, uint upperMask)
	{
		if (lowMask == uint.MaxValue)
			throw new InvalidOperationException("PCI BAR sizing mask is invalid");
		var sizeMask = (lowMask & PCIBaseAddressRegister.MemoryAddressMask) | (ulong)upperMask << 32;
		if (sizeMask == 0 || sizeMask == ulong.MaxValue)
			throw new InvalidOperationException("PCI BAR sizing mask is invalid");
		var size = sizeMask & (~sizeMask + 1);
		if ((sizeMask | (size - 1)) != ulong.MaxValue)
			throw new InvalidOperationException("PCI BAR sizing mask is not contiguous");
		return size;
	}

	private static ulong GetSize(ulong mask, ulong widthMask)
	{
		if (mask == 0)
			throw new InvalidOperationException("PCI BAR sizing mask is invalid");
		var size = mask & (~mask + 1);
		if ((mask | (size - 1)) != widthMask)
			throw new InvalidOperationException("PCI BAR sizing mask is not contiguous");
		return size;
	}

	private static void ValidateAddressRange(ulong address, ulong size, ulong widthMask)
	{
		if (address > widthMask || size - 1 > widthMask - address)
			throw new InvalidOperationException("PCI BAR address range overflows");
	}
}
