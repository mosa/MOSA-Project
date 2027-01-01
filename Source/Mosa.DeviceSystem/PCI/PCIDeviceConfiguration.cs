// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.PCI;

/// <summary>
/// The base class for all PCI devices in the device driver framework. It provides a generic way of initializing and enabling/disabling
/// such devices.
/// </summary>
public class PCIDeviceConfiguration : BaseDeviceConfiguration
{
	#region Properties

	public byte Bus { get; }

	public byte Slot { get; }

	public byte Function { get; }

	public string Name { get; }

	public IPCIController Controller { get; }

	public PCICapability[] Capabilities { get; private set; }

	public BaseAddress[] BaseAddresses { get; } = new BaseAddress[8];

	public ushort VendorID { get; private set; }

	public ushort DeviceID { get; private set; }

	public byte RevisionID { get; private set; }

	public byte ClassCode { get; private set; }

	public byte ProgIF { get; private set; }

	public byte SubClassCode { get; private set; }

	public ushort SubSystemVendorID { get; private set; }

	public ushort SubSystemID { get; private set; }

	public byte IRQ { get; private set; }

	public ushort StatusRegister
	{
		get => Controller.ReadConfig16(this, PCIConfigurationHeader.StatusRegister);
		set => Controller.WriteConfig16(this, PCIConfigurationHeader.StatusRegister, value);
	}

	public ushort CommandRegister
	{
		get => Controller.ReadConfig16(this, PCIConfigurationHeader.CommandRegister);
		set => Controller.WriteConfig16(this, PCIConfigurationHeader.CommandRegister, value);
	}

	#endregion Properties

	public PCIDeviceConfiguration(string pciControllerName, IPCIController pciController, byte bus, byte slot, byte function)
	{
		Bus = bus;
		Slot = slot;
		Function = function;
		Name = $"{pciControllerName}/{bus}.{slot}.{function}";
		Controller = pciController;
	}

	public void Initialize()
	{
		VendorID = Controller.ReadConfig16(this, PCIConfigurationHeader.VendorID);
		DeviceID = Controller.ReadConfig16(this, PCIConfigurationHeader.DeviceID);
		RevisionID = Controller.ReadConfig8(this, PCIConfigurationHeader.RevisionID);
		ClassCode = Controller.ReadConfig8(this, PCIConfigurationHeader.ClassCode);
		ProgIF = Controller.ReadConfig8(this, PCIConfigurationHeader.ProgrammingInterface);
		SubClassCode = Controller.ReadConfig8(this, PCIConfigurationHeader.SubClassCode);
		var headerType = (PCIHeaderType)(Controller.ReadConfig8(this, PCIConfigurationHeader.HeaderType) & PCIConfigurationHeader.HeaderTypeLayoutMask);
		if (headerType == PCIHeaderType.CardBusBridge)
		{
			SubSystemVendorID = Controller.ReadConfig16(this, PCICardBusConfigurationHeader.SubSystemVendorID);
			SubSystemID = Controller.ReadConfig16(this, PCICardBusConfigurationHeader.SubSystemID);
		}
		else if (headerType == PCIHeaderType.Endpoint)
		{
			SubSystemVendorID = Controller.ReadConfig16(this, PCIConfigurationHeader.SubSystemVendorID);
			SubSystemID = Controller.ReadConfig16(this, PCIConfigurationHeader.SubSystemID);
		}
		IRQ = Controller.ReadConfig8(this, PCIConfigurationHeader.InterruptLineRegister);

		InitializeBaseAddresses(headerType);

		// FIXME: Special case for generic VGA
		if (ClassCode == 0x03 && SubClassCode == 0x00 && ProgIF == 0x00)
		{
			BaseAddresses[6] = new BaseAddress(AddressType.Memory, new Pointer(0xA0000), 0x1FFFF, false);
			BaseAddresses[7] = new BaseAddress(AddressType.PortIO, new Pointer(0x3B0), 0x0F, false);
		}

		if ((StatusRegister & (byte)PCIStatus.Capability) == 0)
			return;

		var capabilities = new List<PCICapability>();
		var visited = new bool[PCICapabilityList.ConfigurationSpaceSize / PCICapabilityList.PointerAlignment];
		var capabilityPointer = headerType == PCIHeaderType.CardBusBridge ? PCICardBusConfigurationHeader.CapabilitiesPointer : (byte)PCIConfigurationHeader.CapabilitiesPointer;
		var minimumCapabilityOffset = headerType == PCIHeaderType.CardBusBridge ? PCICardBusConfigurationHeader.FirstCapabilityOffset : PCICapabilityList.FirstStandardCapabilityOffset;
		var ptr = Controller.ReadConfig8(this, capabilityPointer);
		for (var count = 0; count < PCICapabilityList.MaximumTraversalCount && ptr != 0; count++)
		{
			if ((ptr & (PCICapabilityList.PointerAlignment - 1)) != 0 || ptr < minimumCapabilityOffset || ptr > PCICapabilityList.LastCapabilityOffset)
				throw new InvalidOperationException("PCI capability pointer is not aligned or lies outside conventional configuration space");
			if (visited[ptr / PCICapabilityList.PointerAlignment])
				throw new InvalidOperationException("PCI capability list contains a cycle");
			visited[ptr / PCICapabilityList.PointerAlignment] = true;
			var capability = Controller.ReadConfig8(this, (byte)(ptr + PCICapabilityList.EntryIdentifierOffset));
			capabilities.Add(new PCICapability(capability, ptr));
			ptr = Controller.ReadConfig8(this, (byte)(ptr + PCICapabilityList.NextPointerOffset));
		}
		if (ptr != 0)
			throw new InvalidOperationException("PCI capability list exceeds the traversal bound");

		Capabilities = capabilities.ToArray();
	}

	private void InitializeBaseAddresses(PCIHeaderType headerType)
	{
		int barCount;
		switch (headerType)
		{
			case PCIHeaderType.Endpoint: barCount = 6; break;
			case PCIHeaderType.PciToPciBridge: barCount = 2; break;
			case PCIHeaderType.CardBusBridge: barCount = 1; break;
			default: throw new InvalidOperationException("Unsupported PCI header type");
		}
		var addresses = new uint[barCount];
		var masks = new uint[barCount];
		var probeAttempted = new bool[barCount];
		for (var index = 0; index < barCount; index++)
			addresses[index] = Controller.ReadConfig32(this, (byte)(PCIConfigurationHeader.BaseAddressRegisterBase + index * 4));
		var interruptState = HAL.SaveAndDisableInterrupts();
		ushort command = 0;
		var commandRestoreRequired = false;
		Exception firstError = null;
		try
		{
			command = Controller.ReadConfig16(this, PCIConfigurationHeader.CommandRegister);
			var addressDecodingCommands = (ushort)(PCICommand.IOSpaceEnable | PCICommand.MemorySpaceEnable | PCICommand.BusMasterFunctionEnable);
			if ((command & addressDecodingCommands) != 0)
			{
				commandRestoreRequired = true;
				Controller.WriteConfig16(this, PCIConfigurationHeader.CommandRegister, (ushort)(command & ~addressDecodingCommands));
			}
			for (var index = 0; index < barCount; index++)
			{
				if (!RequiresProbe(addresses, index))
					continue;
				probeAttempted[index] = true;
				Controller.WriteConfig32(this, (byte)(PCIConfigurationHeader.BaseAddressRegisterBase + index * 4), uint.MaxValue);
			}
			for (var index = 0; index < barCount; index++)
				if (probeAttempted[index])
					masks[index] = Controller.ReadConfig32(this, (byte)(PCIConfigurationHeader.BaseAddressRegisterBase + index * 4));
		}
		catch (Exception exception)
		{
			firstError = exception;
		}

		for (var index = 0; index < barCount; index++)
		{
			if (!probeAttempted[index])
				continue;
			try
			{
				Controller.WriteConfig32(this, (byte)(PCIConfigurationHeader.BaseAddressRegisterBase + index * 4), addresses[index]);
			}
			catch (Exception exception)
			{
				if (firstError == null)
					firstError = exception;
			}
		}
		if (commandRestoreRequired)
		{
			try
			{
				Controller.WriteConfig16(this, PCIConfigurationHeader.CommandRegister, command);
			}
			catch (Exception exception)
			{
				if (firstError == null)
					firstError = exception;
			}
		}
		try
		{
			HAL.RestoreInterrupts(interruptState);
		}
		catch (Exception exception)
		{
			if (firstError == null)
				firstError = exception;
		}
		if (firstError != null)
			throw firstError;

		for (var index = 0; index < barCount; index++)
		{
			var address = addresses[index];
			if (address == 0 && masks[index] == 0)
				continue;
			if (address == uint.MaxValue || masks[index] == uint.MaxValue)
				throw new InvalidOperationException("PCI BAR value or sizing mask is invalid");
			if ((address & PCIBaseAddressRegister.AddressSpaceMask) == PCIBaseAddressRegister.IOAddressSpace)
			{
				var mask = masks[index] & PCIBaseAddressRegister.IOAddressMask;
				var widthMask = (mask & 0xFFFF0000u) == 0 ? ushort.MaxValue : uint.MaxValue;
				var size = GetBarSize(mask, widthMask);
				var baseAddress = (ulong)(address & PCIBaseAddressRegister.IOAddressMask);
				ValidateBarRange(baseAddress, size, widthMask);
				BaseAddresses[index] = new BaseAddress(AddressType.PortIO, baseAddress, size, false, false);
				continue;
			}

			var prefetchable = (address & PCIBaseAddressRegister.PrefetchableMask) != 0;
			var type = (address & PCIBaseAddressRegister.MemoryTypeMask) >> 1;
			if (type == (PCIBaseAddressRegister.MemoryType32 >> 1) || type == (PCIBaseAddressRegister.MemoryTypeBelow1MiB >> 1))
			{
				var size = GetBarSize(masks[index] & PCIBaseAddressRegister.MemoryAddressMask, uint.MaxValue);
				var baseAddress = (ulong)(address & PCIBaseAddressRegister.MemoryAddressMask);
				ValidateBarRange(baseAddress, size, uint.MaxValue);
				BaseAddresses[index] = new BaseAddress(AddressType.Memory, baseAddress, size, prefetchable, false);
				continue;
			}
			if (type != (PCIBaseAddressRegister.MemoryType64 >> 1))
				throw new InvalidOperationException("Reserved PCI memory BAR type");
			if (index + 1 >= barCount)
				throw new InvalidOperationException("A 64-bit PCI BAR requires an upper BAR");
			var address64 = (address & PCIBaseAddressRegister.MemoryAddressMask) | (ulong)addresses[index + 1] << 32;
			var size64 = Get64BitBarSize(masks[index], masks[index + 1]);
			ValidateBarRange(address64, size64, ulong.MaxValue);
			BaseAddresses[index] = new BaseAddress(AddressType.Memory, address64, size64, prefetchable, true);
			BaseAddresses[index + 1] = new BaseAddress(AddressType.Memory, (ulong)addresses[index + 1] << 32, 0, prefetchable, true, true);
			index++;
		}
	}

	private static bool RequiresProbe(uint[] addresses, int index)
	{
		if (addresses[index] != 0)
			return true;
		if (index == 0)
			return false;

		var previous = addresses[index - 1];
		return (previous & PCIBaseAddressRegister.AddressSpaceMask) != PCIBaseAddressRegister.IOAddressSpace &&
			((previous & PCIBaseAddressRegister.MemoryTypeMask) >> 1) == (PCIBaseAddressRegister.MemoryType64 >> 1);
	}

	private static ulong Get64BitBarSize(uint lowMask, uint upperMask)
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

	private static ulong GetBarSize(ulong mask, ulong widthMask)
	{
		if (mask == 0)
			throw new InvalidOperationException("PCI BAR sizing mask is invalid");
		var size = mask & (~mask + 1);
		if ((mask | (size - 1)) != widthMask)
			throw new InvalidOperationException("PCI BAR sizing mask is not contiguous");
		return size;
	}

	private static void ValidateBarRange(ulong address, ulong size, ulong widthMask)
	{
		if (address > widthMask || size - 1 > widthMask - address)
			throw new InvalidOperationException("PCI BAR address range overflows");
	}

	public void EnableDevice()
		=> CommandRegister = (ushort)(CommandRegister | PCICommand.IOSpaceEnable | PCICommand.BusMasterFunctionEnable | PCICommand.MemorySpaceEnable);

	public void DisableDevice()
		=> CommandRegister = (ushort)(CommandRegister & ~(PCICommand.IOSpaceEnable | PCICommand.BusMasterFunctionEnable | PCICommand.MemorySpaceEnable));
}
