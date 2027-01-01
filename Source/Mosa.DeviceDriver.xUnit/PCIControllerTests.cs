// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mosa.DeviceDriver.ISA;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class PCIControllerTests : IDisposable
{
	private readonly PortHardwareAbstraction hal = new PortHardwareAbstraction();

	public PCIControllerTests() => HAL.Set(hal);

	[Fact]
	public void ConfigurationAddressRetainsAllSlotBitsAndUsesNaturalDataLanes()
	{
		var controller = CreateController();
		var configuration = new PCIDeviceConfiguration("test", controller, 0x12, 31, 7);
		hal.SetConfiguration(configuration, 0x3C, 0x11223344);
		hal.SetConfiguration(configuration, 0x10, 0x55667788);

		controller.WriteConfig8(configuration, 0x3D, 0xA5);
		Assert.Equal(0x1122A544u, hal.GetConfiguration(configuration, 0x3C));
		controller.WriteConfig16(configuration, 0x3E, 0xBEEF);
		Assert.Equal(0xBEEFA544u, hal.GetConfiguration(configuration, 0x3C));
		controller.WriteConfig32(configuration, 0x10, 0x12345678);

		Assert.Equal(0x12345678u, hal.GetConfiguration(configuration, 0x10));
		Assert.Equal(0x80000000u | 0x12u << 16 | 31u << 11 | 7u << 8 | 0x10u, hal.LastAddress);
	}

	[Fact]
	public void ConfigurationReadsUseTheSameNaturalLanes()
	{
		var controller = CreateController();
		var configuration = new PCIDeviceConfiguration("test", controller, 1, 16, 2);
		hal.SetConfiguration(configuration, 0x3C, 0x1234A55A);

		Assert.Equal(0xA5, controller.ReadConfig8(configuration, 0x3D));
		Assert.Equal(0x1234, controller.ReadConfig16(configuration, 0x3E));
		Assert.Equal(0x1234A55Au, controller.ReadConfig32(configuration, 0x3C));
		Assert.Equal(0x80000000u | 1u << 16 | 16u << 11 | 2u << 8 | 0x3Cu, hal.LastAddress);
	}

	[Fact]
	public void MisalignedAndOutOfRangeAccessesAreRejectedBeforePortIO()
	{
		var controller = CreateController();
		var configuration = new PCIDeviceConfiguration("test", controller, 0, 0, 0);
		var operations = hal.Operations.Count;

		Assert.Throws<ArgumentException>(() => controller.ReadConfig32(configuration, 2));
		Assert.Throws<ArgumentException>(() => controller.WriteConfig16(configuration, 1, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => controller.ReadConfig32(configuration, 0xFE));
		Assert.Equal(operations, hal.Operations.Count);
	}

	[Fact]
	public async Task SelectorAndDataAccessAreOneLockedTransaction()
	{
		var controller = CreateController();
		var configuration = new PCIDeviceConfiguration("test", controller, 0, 1, 0);
		var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var hook = new Action(() =>
		{
			hal.BeforeDataRead = null;
			firstEntered.TrySetResult(true);
			releaseFirst.Task.GetAwaiter().GetResult();
		});
		hal.BeforeDataRead = hook;
		var first = Task.Run(() => controller.ReadConfig8(configuration, 0x34));
		try
		{
			await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
			var second = Task.Run(() => controller.WriteConfig8(configuration, 0x35, 0x44));
			await Task.Delay(50);
			Assert.Equal(1, hal.AddressWrites);
			releaseFirst.SetResult(true);
			await first.WaitAsync(TimeSpan.FromSeconds(10));
			await second.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(2, hal.AddressWrites);
		}
		finally
		{
			hal.BeforeDataRead = null;
			releaseFirst.TrySetResult(true);
			await first.WaitAsync(TimeSpan.FromSeconds(10));
		}
	}

	public void Dispose() => hal.BeforeDataRead = null;

	private PCIController CreateController()
	{
		var controller = new PCIController();
		var resources = new HardwareResources(new List<IOPortRegion> { new IOPortRegion(0xCF8, 8) }, new List<AddressRegion>(), (InterruptDescriptor?)null);
		controller.Setup(new Device { Resources = resources });
		controller.Initialize();
		hal.Operations.Clear();
		hal.AddressWrites = 0;
		return controller;
	}

	private sealed class PortHardwareAbstraction : FakeHardwareAbstraction
	{
		private readonly Dictionary<uint, uint> configuration = new Dictionary<uint, uint>();
		private uint selector;

		public List<string> Operations { get; } = new List<string>();

		public uint LastAddress => selector;

		public int AddressWrites { get; set; }

		public Action BeforeDataRead { get; set; }

		public void SetConfiguration(PCIDeviceConfiguration device, byte register, uint value) => configuration[GetKey(device, register)] = value;

		public uint GetConfiguration(PCIDeviceConfiguration device, byte register) => configuration.TryGetValue(GetKey(device, register), out var value) ? value : 0;

		public override void Out32(ushort address, uint data)
		{
			Operations.Add($"out32:{address:X}:{data:X8}");
			if (address == 0xCF8)
			{
				selector = data;
				AddressWrites++;
				return;
			}
			WriteData(address, data, 4);
		}

		public override uint In32(ushort address)
		{
			Operations.Add($"in32:{address:X}");
			BeforeDataRead?.Invoke();
			return ReadData(address, 4);
		}

		public override byte In8(ushort address)
		{
			Operations.Add($"in8:{address:X}");
			BeforeDataRead?.Invoke();
			return (byte)ReadData(address, 1);
		}

		public override ushort In16(ushort address)
		{
			Operations.Add($"in16:{address:X}");
			BeforeDataRead?.Invoke();
			return (ushort)ReadData(address, 2);
		}

		public override void Out8(ushort address, byte data)
		{
			Operations.Add($"out8:{address:X}:{data:X2}");
			WriteData(address, data, 1);
		}

		public override void Out16(ushort address, ushort data)
		{
			Operations.Add($"out16:{address:X}:{data:X4}");
			WriteData(address, data, 2);
		}

		private uint ReadData(ushort address, uint width)
		{
			if (address < 0xCFC || address > 0xCFF)
				return 0;
			var register = (byte)((selector & 0xFC) + address - 0xCFC);
			var value = configuration.TryGetValue(selector & 0xFFFFFF00u | (uint)register, out var word) ? word : configuration.TryGetValue(selector & 0xFFFFFF00u | (uint)(register & 0xFC), out word) ? word : 0;
			return (value >> ((register & 3) * 8)) & Mask(width);
		}

		private void WriteData(ushort address, uint data, uint width)
		{
			if (address < 0xCFC || address > 0xCFF)
				return;
			var register = (byte)((selector & 0xFC) + address - 0xCFC);
			var key = selector & 0xFFFFFF00u | (uint)(register & 0xFC);
			configuration.TryGetValue(key, out var old);
			var shift = (register & 3) * 8;
			var mask = Mask(width) << shift;
			configuration[key] = (old & ~mask) | ((data & Mask(width)) << shift);
		}

		private static uint Mask(uint width) => width == 4 ? uint.MaxValue : (1u << (int)(width * 8)) - 1;

		private static uint GetKey(PCIDeviceConfiguration device, byte register) => 0x80000000u | (uint)device.Bus << 16 | (uint)(device.Slot & 0x1F) << 11 | (uint)(device.Function & 7) << 8 | (uint)(register & 0xFC);
	}
}
