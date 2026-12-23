// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.PCI;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Adapts MOSA's PCI controller to bounded conventional configuration-space access.
/// </summary>
public sealed class VirtIOPciControllerConfigurationSpace : IVirtIOPciConfigurationSpace
{
	private readonly PCIDeviceConfiguration configuration;
	private readonly IPCIController controller;
	private readonly object sync;

	public VirtIOPciControllerConfigurationSpace(PCIDeviceConfiguration configuration)
	{
		this.configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
		controller = configuration.Controller ?? throw new ArgumentException("PCI controller is missing", nameof(configuration));
		sync = controller;
	}

	internal object Sync => sync;

	public byte Read8(uint offset)
	{
		CheckOffset(offset, 1, 1);
		return controller.ReadConfig8(configuration, (byte)offset);
	}

	public ushort Read16(uint offset)
	{
		CheckOffset(offset, 2, 2);
		return controller.ReadConfig16(configuration, (byte)offset);
	}

	public uint Read32(uint offset)
	{
		CheckOffset(offset, 4, 4);
		return controller.ReadConfig32(configuration, (byte)offset);
	}

	public void Write8(uint offset, byte value)
	{
		CheckOffset(offset, 1, 1);
		controller.WriteConfig8(configuration, (byte)offset, value);
	}

	public void Write16(uint offset, ushort value)
	{
		CheckOffset(offset, 2, 2);
		controller.WriteConfig16(configuration, (byte)offset, value);
	}

	public void Write32(uint offset, uint value)
	{
		CheckOffset(offset, 4, 4);
		controller.WriteConfig32(configuration, (byte)offset, value);
	}

	private static void CheckOffset(uint offset, uint width, uint alignment)
	{
		if ((offset & (alignment - 1)) != 0)
			throw new ArgumentException("PCI configuration access is not aligned", nameof(offset));
		if (offset > 256 || width > 256 - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
	}
}
