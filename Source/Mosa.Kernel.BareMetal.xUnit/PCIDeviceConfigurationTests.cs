// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.PCI;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class PCIDeviceConfigurationTests
{
	private sealed class Controller : IPCIController
	{
		internal const uint OriginalAddress = 0x1000;
		internal uint Address = OriginalAddress;
		internal bool FailMaskRead;
		internal bool FailRestore;
		internal readonly List<uint> ProbeInterruptStates = new();
		internal readonly List<uint> Writes = new();

		public uint ReadConfig32(byte bus, byte slot, byte function, byte register) => throw new NotSupportedException();

		public uint ReadConfig32(PCIDeviceConfiguration configuration, byte register)
		{
			if (register != PCIConfigurationHeader.BaseAddressRegisterBase)
				return 0;

			if (Address != uint.MaxValue)
				return Address;

			ProbeInterruptStates.Add(HAL.InterruptState);

			if (FailMaskRead)
				throw new InvalidOperationException("Probe failed");

			return 0xFFFFF000;
		}

		public ushort ReadConfig16(PCIDeviceConfiguration configuration, byte register) => 0;
		public byte ReadConfig8(PCIDeviceConfiguration configuration, byte register) => 0;

		public void WriteConfig32(PCIDeviceConfiguration configuration, byte register, uint value)
		{
			ProbeInterruptStates.Add(HAL.InterruptState);
			Writes.Add(value);

			if (FailRestore && value == OriginalAddress)
				throw new InvalidOperationException("Restore failed");

			Address = value;
		}

		public void WriteConfig16(PCIDeviceConfiguration configuration, byte register, ushort value) => throw new NotSupportedException();
		public void WriteConfig8(PCIDeviceConfiguration configuration, byte register, byte value) => throw new NotSupportedException();
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(0x200u)]
	public void ProbeRestoresBarAndPreviousInterruptState(uint initialState)
	{
		var controller = new Controller();
		var configuration = new PCIDeviceConfiguration("test", controller, 0, 0, 0);
		HAL.InterruptState = initialState;

		configuration.Initialize();

		Assert.Equal(initialState, HAL.InterruptState);
		Assert.Equal(Controller.OriginalAddress, controller.Address);
		Assert.Equal(new[] { uint.MaxValue, Controller.OriginalAddress }, controller.Writes);
		Assert.Equal(new[] { 0u, 0u, 0u }, controller.ProbeInterruptStates);
		Assert.Equal(4096u, configuration.BaseAddresses[0].Size);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(0x200u)]
	public void FailedMaskReadRestoresBarAndPreviousInterruptState(uint initialState)
	{
		var controller = new Controller { FailMaskRead = true };
		var configuration = new PCIDeviceConfiguration("test", controller, 0, 0, 0);
		HAL.InterruptState = initialState;

		Assert.Throws<InvalidOperationException>(configuration.Initialize);

		Assert.Equal(initialState, HAL.InterruptState);
		Assert.Equal(Controller.OriginalAddress, controller.Address);
		Assert.Equal(new[] { uint.MaxValue, Controller.OriginalAddress }, controller.Writes);
		Assert.Equal(new[] { 0u, 0u, 0u }, controller.ProbeInterruptStates);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(0x200u)]
	public void FailedBarRestoreStillRestoresInterruptState(uint initialState)
	{
		var controller = new Controller { FailRestore = true };
		var configuration = new PCIDeviceConfiguration("test", controller, 0, 0, 0);
		HAL.InterruptState = initialState;

		Assert.Throws<InvalidOperationException>(configuration.Initialize);

		Assert.Equal(initialState, HAL.InterruptState);
		Assert.Equal(new[] { uint.MaxValue, Controller.OriginalAddress }, controller.Writes);
		Assert.Equal(new[] { 0u, 0u, 0u }, controller.ProbeInterruptStates);
	}
}
