// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Bounded access to the standard RISC-V QEMU fw_cfg MMIO interface.</summary>
internal static class QemuFirmwareConfigurationMmio
{
	private const ulong DmaSignature = 0x51454D5520434647;
	private const uint DmaError = 1;
	private const uint DmaSelect = 8;
	private const uint DmaWrite = 0x10;
	private const int MaximumDmaPolls = 1_000_000;
	private static ulong baseAddress;
	private static Pointer workspace;
	private static bool available;

	internal static bool Available => available;

	internal static bool TryInitialize(ulong address, ulong size, Pointer dmaWorkspace)
	{
		available = false;
		baseAddress = address;
		workspace = dmaWorkspace;
		if (address == 0 || size < 0x18 || (address & 7) != 0 || dmaWorkspace.IsNull || (dmaWorkspace.ToUInt64() & 7) != 0)
			return false;
		var registers = new Pointer(address);
		if (ReadBigEndianRegister64(registers, 0x10) != DmaSignature)
			return false;
		Select(0);
		if (ReadData() != (byte)'Q' || ReadData() != (byte)'E' || ReadData() != (byte)'M' || ReadData() != (byte)'U')
			return false;
		available = true;
		return true;
	}

	internal static bool TryFindRamfb(out ushort selector, out uint size)
	{
		var access = new MmioAccess(baseAddress);
		return RamfbDirectory.TryFind(ref access, available, out selector, out size);
	}

	private readonly struct MmioAccess : IRamfbFirmwareAccess
	{
		private readonly ulong address;

		internal MmioAccess(ulong address) => this.address = address;

		public void Select(ushort selector)
		{
			var registers = new Pointer(address);
			// MMIO selector writes are 16-bit big-endian.
			Native.MmioStore16(registers + 8, (ushort)((selector >> 8) | selector << 8));
			Native.DeviceFence();
		}

		public bool TryReadData(out byte value)
		{
			Native.DeviceFence();
			value = Native.MmioLoad8(new Pointer(address));
			return true;
		}
	}

	internal static bool TryWriteRamfb(ushort selector, Pointer configuration)
	{
		if (!available || selector < RamfbProtocol.FirstFileSelector || configuration.IsNull)
			return false;
		for (var offset = 0u; offset < RamfbProtocol.ConfigurationSize; offset++)
			workspace.Store8(16 + offset, configuration.Load8(offset));
		return TryDma(workspace + 16, RamfbProtocol.ConfigurationSize, (uint)selector << 16 | DmaSelect | DmaWrite);
	}

	private static bool TryDma(Pointer data, uint length, uint control)
	{
		// FWCfgDmaAccess: big-endian control, length, then 64-bit physical address.
		WriteBigEndian32(workspace, 0, control);
		WriteBigEndian32(workspace, 4, length);
		WriteBigEndian64(workspace, 8, data.ToUInt64());
		Native.Fence();
		var registers = new Pointer(baseAddress);
		// The DMA MMIO region is big-endian. Write the high dword first; the low
		// dword triggers the transfer. Each register store is byte-swapped.
		WriteBigEndianRegister32(registers, 0x10, (uint)(workspace.ToUInt64() >> 32));
		Native.DeviceFence();
		WriteBigEndianRegister32(registers, 0x14, (uint)workspace.ToUInt64());
		Native.DeviceFence();
		for (var poll = 0; poll < MaximumDmaPolls; poll++)
		{
			Native.Fence();
			var result = ReadBigEndian32(workspace, 0);
			if (result == 0)
				return true;
			if ((result & DmaError) != 0)
				return false;
			Native.Nop();
		}
		return false;
	}

	private static void Select(ushort selector) => new MmioAccess(baseAddress).Select(selector);

	private static byte ReadData()
	{
		Native.DeviceFence();
		return Native.MmioLoad8(new Pointer(baseAddress));
	}

	private static uint ReadBigEndian32(Pointer address, uint offset) => RamfbProtocol.ReadUInt32BigEndian(
		address.Load8(offset), address.Load8(offset + 1), address.Load8(offset + 2), address.Load8(offset + 3));

	private static uint ReadBigEndianRegister32(Pointer address, uint offset)
	{
		Native.DeviceFence();
		return RamfbProtocol.ReadUInt32BigEndian(
			Native.MmioLoad8(address + offset), Native.MmioLoad8(address + offset + 1),
			Native.MmioLoad8(address + offset + 2), Native.MmioLoad8(address + offset + 3));
	}

	private static ulong ReadBigEndianRegister64(Pointer address, uint offset)
	{
		var value = 0UL;
		for (var index = 0u; index < 8; index++)
		{
			Native.DeviceFence();
			value = value << 8 | Native.MmioLoad8(address + offset + index);
		}
		return value;
	}

	private static ulong ReadBigEndian64(Pointer address, uint offset)
	{
		var value = 0UL;
		for (var index = 0u; index < 8; index++)
			value = value << 8 | address.Load8(offset + index);
		return value;
	}

	private static void WriteBigEndian32(Pointer address, uint offset, uint value)
	{
		address.Store8(offset, (byte)(value >> 24));
		address.Store8(offset + 1, (byte)(value >> 16));
		address.Store8(offset + 2, (byte)(value >> 8));
		address.Store8(offset + 3, (byte)value);
	}

	private static void WriteBigEndian64(Pointer address, uint offset, ulong value)
	{
		WriteBigEndian32(address, offset, (uint)(value >> 32));
		WriteBigEndian32(address, offset + 4, (uint)value);
	}

	private static void WriteBigEndianRegister32(Pointer address, uint offset, uint value)
	{
		Native.MmioStore32(address + offset, value >> 24 | value >> 8 & 0xFF00 | value << 8 & 0xFF0000 | value << 24);
		Native.DeviceFence();
	}
}
