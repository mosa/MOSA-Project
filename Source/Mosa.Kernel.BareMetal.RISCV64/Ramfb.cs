// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Configures QEMU's guest-RAM framebuffer through coherent fw_cfg DMA.</summary>
internal static class Ramfb
{
	internal static bool TryConfigure(RISCV64PlatformInventory inventory, ulong workspaceAddress, ulong framebufferAddress)
	{
		if (inventory.FirmwareConfigurationAddress == 0 || !inventory.FirmwareConfigurationDmaCoherent ||
			workspaceAddress == 0 || (workspaceAddress & 7) != 0 || framebufferAddress == 0 || (framebufferAddress & 0xFFF) != 0)
			return false;
		var workspace = new Pointer(workspaceAddress);
		if (!QemuFirmwareConfigurationMmio.TryInitialize(inventory.FirmwareConfigurationAddress,
			inventory.FirmwareConfigurationSize, workspace) ||
			!QemuFirmwareConfigurationMmio.TryFindRamfb(out var selector, out var size) || size != RamfbProtocol.ConfigurationSize)
			return false;
		var configuration = workspace + 64;
		WriteBigEndian64(configuration, 0, framebufferAddress);
		WriteBigEndian32(configuration, 8, RamfbProtocol.Xrgb8888);
		WriteBigEndian32(configuration, 12, 0);
		WriteBigEndian32(configuration, 16, RamfbProtocol.Width);
		WriteBigEndian32(configuration, 20, RamfbProtocol.Height);
		WriteBigEndian32(configuration, 24, RamfbProtocol.Pitch);
		if (!QemuFirmwareConfigurationMmio.TryWriteRamfb(selector, configuration))
			return false;
		var framebuffer = new Pointer(framebufferAddress);
		for (var offset = 0u; offset < RamfbProtocol.FramebufferSize; offset += 4)
			framebuffer.Store32(offset, 0);
		Native.Fence();
		return true;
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
}
