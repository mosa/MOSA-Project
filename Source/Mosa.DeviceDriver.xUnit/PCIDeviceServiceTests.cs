// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.PCI;
using Mosa.DeviceSystem.Services;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class PCIDeviceServiceTests
{
	[Fact]
	public void EnumerationIncludesMaximumBusSlotAndFunction()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		var devices = new DeviceService();
		var controller = new BoundaryPciController();
		manager.AddService(devices);
		devices.Initialize(controller, null, true);

		manager.AddService(new PCIDeviceService());

		Assert.Equal(256 * 32 * 8, controller.IdentityReads);
		Assert.Contains(((byte)255, (byte)0, (byte)0), controller.Visited);
		Assert.Contains(((byte)0, (byte)31, (byte)0), controller.Visited);
		Assert.Contains(((byte)0, (byte)0, (byte)7), controller.Visited);
	}

	[Fact]
	public void PciInterruptResourceRetainsIntxElectricalCharacteristics()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		var devices = new DeviceService();
		manager.AddService(devices);
		devices.Initialize(new SinglePciDeviceController(), null, true);

		manager.AddService(new PCIDeviceService());

		var device = Assert.Single(devices.GetAllDevices(DeviceBusType.PCI));
		var interrupt = Assert.IsType<InterruptDescriptor>(device.Resources.Interrupt);
		Assert.Equal(11u, interrupt.GlobalSystemInterrupt);
		Assert.Equal(InterruptTrigger.Level, interrupt.Trigger);
		Assert.Equal(InterruptPolarity.ActiveLow, interrupt.Polarity);
	}

	[Fact]
	public void Full64KiBIoBarIsRejectedInsteadOfTruncated()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		var devices = new DeviceService();
		var controller = new SingleBarPciController();
		manager.AddService(devices);
		devices.Initialize(controller, null, true);

		Assert.Throws<InvalidOperationException>(() => manager.AddService(new PCIDeviceService()));
	}

	private class BoundaryPciController : BaseDeviceDriver, IPCIController
	{
		public int IdentityReads { get; private set; }

		public HashSet<(byte Bus, byte Slot, byte Function)> Visited { get; } = new HashSet<(byte, byte, byte)>();

		public override void Initialize() { }

		public uint ReadConfig32(byte bus, byte slot, byte function, byte register)
			=> ReadConfig32(new PCIDeviceConfiguration("test", this, bus, slot, function), register);

		public virtual uint ReadConfig32(PCIDeviceConfiguration configuration, byte register)
		{
			if (register != 0)
				return 0;
			IdentityReads++;
			Visited.Add((configuration.Bus, configuration.Slot, configuration.Function));
			return uint.MaxValue;
		}

		public virtual ushort ReadConfig16(PCIDeviceConfiguration configuration, byte register) => 0;
		public virtual byte ReadConfig8(PCIDeviceConfiguration configuration, byte register) => 0;
		public virtual void WriteConfig32(PCIDeviceConfiguration configuration, byte register, uint value) { }
		public virtual void WriteConfig16(PCIDeviceConfiguration configuration, byte register, ushort value) { }
		public virtual void WriteConfig8(PCIDeviceConfiguration configuration, byte register, byte value) { }
	}

	private sealed class SinglePciDeviceController : BoundaryPciController
	{
		public override uint ReadConfig32(PCIDeviceConfiguration configuration, byte register)
		{
			if (configuration.Bus != 0 || configuration.Slot != 0 || configuration.Function != 0)
				return uint.MaxValue;
			return register == 0 ? 0x10421AF4u : 0;
		}

		public override ushort ReadConfig16(PCIDeviceConfiguration configuration, byte register)
			=> register == 0 ? (ushort)0x1AF4 : register == 2 ? (ushort)0x1042 : (ushort)0;

		public override byte ReadConfig8(PCIDeviceConfiguration configuration, byte register)
			=> register == PCIConfigurationHeader.InterruptLineRegister ? (byte)11 : (byte)0;
	}

	private sealed class SingleBarPciController : BoundaryPciController
	{
		private bool present = true;
		private bool sizing;

		public override uint ReadConfig32(PCIDeviceConfiguration configuration, byte register)
		{
			if (!present || configuration.Bus != 0 || configuration.Slot != 0 || configuration.Function != 0)
				return uint.MaxValue;
			if (register == 0x10 && sizing)
			{
				sizing = false;
				return 0xFFFF0001;
			}
			if (register == 0)
				return 0x00001AF4;
			if (register == 0x10)
				return 0x00000001;
			return 0;
		}

		public override ushort ReadConfig16(PCIDeviceConfiguration configuration, byte register)
		{
			if (register == 0x00)
				return 0x1AF4;
			if (register == 0x02)
				return 0x1042;
			return 0;
		}

		public override void WriteConfig32(PCIDeviceConfiguration configuration, byte register, uint value)
		{
			if (register == 0x10 && value == uint.MaxValue)
				sizing = true;
			else if (register == 0x10)
				sizing = false;
		}
	}
}
