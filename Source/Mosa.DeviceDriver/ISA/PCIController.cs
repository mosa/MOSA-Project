// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.PCI;

using System;

namespace Mosa.DeviceDriver.ISA;

/// <summary>
/// A device driver which queries the PCI controller in the system. It implements the <see cref="IPCIController"/> interface.
/// </summary>
//[ISADeviceDriver(AutoLoad = true, BasePort = 0x0CF8, PortRange = 8, Platforms = PlatformArchitecture.X86AndX64)]
public sealed class PCIController : BaseDeviceDriver, IPCIController
{
	private const uint BaseValue = 0x80000000;

	private IOPortReadWrite configAddress, configData;
	private readonly object configSync = new object();

	public override void Initialize()
	{
		Device.Name = "PCIController_0x" + Device.Resources.IOPortRegions[0].BaseIOPort.ToString("X");

		configAddress = Device.Resources.GetIOPortReadWrite(0, 0);
		configData = Device.Resources.GetIOPortReadWrite(0, 4);
	}

	public override void Probe()
	{
		lock (configSync)
		{
			configAddress.Write32(BaseValue);
			var found = configAddress.Read32() == BaseValue;

			Device.Status = found ? DeviceStatus.Available : DeviceStatus.NotFound;
		}
	}

	public override void Start()
	{
		if (Device.Status == DeviceStatus.Available)
			Device.Status = DeviceStatus.Online;
	}

	[Mosa.Runtime.NoSafePoint]
	public override bool OnInterrupt() => false;

	internal static uint GetIndex(byte bus, byte slot, byte function, byte register)
	{
		ValidateRegister(register, 1);
		return BaseValue
			   | (uint)((bus & 0xFF) << 16)
			   | (uint)((slot & 0x1F) << 11)
			   | (uint)((function & 0x07) << 8)
			   | (uint)(register & 0xFC);
	}

	private static void ValidateRegister(byte register, uint width)
	{
		if (width > 256u - register)
			throw new ArgumentOutOfRangeException(nameof(register));
	}

	private IOPortReadWrite GetDataPort(byte register) => Device.Resources.GetIOPortReadWrite(0, (ushort)(4 + (register & 3)));

	#region IPCIController

	public uint ReadConfig32(byte bus, byte slot, byte function, byte register)
	{
		ValidateRegister(register, 4);
		if ((register & 3) != 0)
			throw new ArgumentException("PCI configuration read is not aligned", nameof(register));
		lock (configSync)
		{
			configAddress.Write32(GetIndex(bus, slot, function, register));
			return configData.Read32();
		}
	}

	public uint ReadConfig32(PCIDeviceConfiguration configuration, byte register)
		=> ReadConfig32(configuration.Bus, configuration.Slot, configuration.Function, register);

	public ushort ReadConfig16(PCIDeviceConfiguration configuration, byte register)
	{
		ValidateRegister(register, 2);
		if ((register & 1) != 0)
			throw new ArgumentException("PCI configuration read is not aligned", nameof(register));
		lock (configSync)
		{
			configAddress.Write32(GetIndex(configuration.Bus, configuration.Slot, configuration.Function, register));
			return GetDataPort(register).Read16();
		}
	}

	public byte ReadConfig8(PCIDeviceConfiguration configuration, byte register)
	{
		lock (configSync)
		{
			configAddress.Write32(GetIndex(configuration.Bus, configuration.Slot, configuration.Function, register));
			return GetDataPort(register).Read8();
		}
	}

	public void WriteConfig32(PCIDeviceConfiguration configuration, byte register, uint value)
	{
		ValidateRegister(register, 4);
		if ((register & 3) != 0)
			throw new ArgumentException("PCI configuration write is not aligned", nameof(register));
		lock (configSync)
		{
			configAddress.Write32(GetIndex(configuration.Bus, configuration.Slot, configuration.Function, register));
			configData.Write32(value);
		}
	}

	public void WriteConfig16(PCIDeviceConfiguration configuration, byte register, ushort value)
	{
		ValidateRegister(register, 2);
		if ((register & 1) != 0)
			throw new ArgumentException("PCI configuration write is not aligned", nameof(register));
		lock (configSync)
		{
			configAddress.Write32(GetIndex(configuration.Bus, configuration.Slot, configuration.Function, register));
			GetDataPort(register).Write16(value);
		}
	}

	public void WriteConfig8(PCIDeviceConfiguration configuration, byte register, byte value)
	{
		lock (configSync)
		{
			configAddress.Write32(GetIndex(configuration.Bus, configuration.Slot, configuration.Function, register));
			GetDataPort(register).Write8(value);
		}
	}

	#endregion IPCIController
}
