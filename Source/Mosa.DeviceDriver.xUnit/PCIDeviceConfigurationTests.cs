// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class PCIDeviceConfigurationTests
{
	[Fact]
	public void HeaderLayoutsKeepSharedNumericOffsetsDistinct()
	{
		Assert.Equal(0x14, PCIConfigurationHeader.BaseAddressRegister2);
		Assert.Equal(0x14, PCICardBusConfigurationHeader.CapabilitiesPointer);
		Assert.NotEqual(PCIConfigurationHeader.CapabilitiesPointer, PCICardBusConfigurationHeader.CapabilitiesPointer);
		Assert.Equal(0x40, PCICardBusConfigurationHeader.SubSystemVendorID);
		Assert.Equal(0x42, PCICardBusConfigurationHeader.SubSystemID);
		Assert.Equal(0x80, PCICardBusConfigurationHeader.FirstCapabilityOffset);
		Assert.Equal(0xFC, PCICapabilityList.LastCapabilityOffset);
		Assert.Equal(48, PCICapabilityList.MaximumTraversalCount);
		Assert.Equal(0xFFFFFFFCu, PCIBaseAddressRegister.IOAddressMask);
		Assert.Equal(0xFFFFFFF0u, PCIBaseAddressRegister.MemoryAddressMask);
	}

	[Fact]
	public void InitializeDecodesFullWidthBarsAndPrefetchFlag()
	{
		var controller = CreateController();
		controller.Set32(0x10, 0x0000C009);
		controller.SetSizingMask(0x10, 0xFFFFFF01);
		controller.Set32(0x14, 0x0000000C);
		controller.Set32(0x18, 0x00000002);
		controller.SetSizingMask(0x14, 0);
		controller.SetSizingMask(0x18, uint.MaxValue);
		var configuration = CreateConfiguration(controller);

		configuration.Initialize();

		Assert.Equal(AddressType.PortIO, configuration.BaseAddresses[0].Region);
		Assert.Equal(0xC008ul, configuration.BaseAddresses[0].Address64);
		Assert.Equal(0x100ul, configuration.BaseAddresses[0].Size64);
		Assert.Equal(AddressType.Memory, configuration.BaseAddresses[1].Region);
		Assert.Equal(0x200000000ul, configuration.BaseAddresses[1].Address64);
		Assert.Equal(0x100000000ul, configuration.BaseAddresses[1].Size64);
		Assert.True(configuration.BaseAddresses[1].Prefetchable);
		Assert.True(configuration.BaseAddresses[1].Is64Bit);
		Assert.True(configuration.BaseAddresses[2].IsUpper);
		Assert.Equal(0u, configuration.BaseAddresses[1].Size);
		Assert.Equal(0x0000C009u, controller.Get32(0x10));
		Assert.Equal(0x0000000Cu, controller.Get32(0x14));
		Assert.Equal(0x00000002u, controller.Get32(0x18));
	}

	[Fact]
	public void InitializeDecodes16BitIoBar()
	{
		var controller = CreateController();
		controller.Set32(0x10, 0x00003001);
		controller.SetSizingMask(0x10, 0x0000FFC1);
		var configuration = CreateConfiguration(controller);

		configuration.Initialize();

		Assert.Equal(AddressType.PortIO, configuration.BaseAddresses[0].Region);
		Assert.Equal(0x3000ul, configuration.BaseAddresses[0].Address64);
		Assert.Equal(0x40ul, configuration.BaseAddresses[0].Size64);
		Assert.Equal(0x00003001u, controller.Get32(0x10));
	}

	[Theory]
	[InlineData(0x00013001u, 0x0000FFC1u)]
	[InlineData(0x00003001u, 0x0000FE81u)]
	[InlineData(0x00003001u, 0x00000001u)]
	public void InitializeRejectsInvalid16BitIoBars(uint address, uint mask)
	{
		var controller = CreateController();
		controller.Set32(0x10, address);
		controller.SetSizingMask(0x10, mask);

		Assert.Throws<InvalidOperationException>(() => CreateConfiguration(controller).Initialize());
		Assert.Equal(address, controller.Get32(0x10));
	}

	[Fact]
	public void InitializeRestoresBarsCommandAndInterruptStateAfterFailure()
	{
		var controller = CreateController();
		controller.Set16(0x04, 0x0007);
		for (var index = 0; index < 6; index++)
		{
			var register = (byte)(0x10 + index * 4);
			controller.Set32(register, 0x10000000u + (uint)index * 0x1000);
			controller.SetSizingMask(register, 0xFFFFF000);
		}
		controller.ThrowOnWriteRegister = 0x10;
		controller.ThrowOnWriteValue = 0x10000000;
		controller.ThrowOnlyOnce = true;
		var hal = new InterruptTrackingHal();
		HAL.Set(hal);
		var configuration = CreateConfiguration(controller);

		Assert.Throws<InvalidOperationException>(() => configuration.Initialize());

		for (var index = 1; index < 6; index++)
			Assert.Equal(0x10000000u + (uint)index * 0x1000, controller.Get32((byte)(0x10 + index * 4)));
		Assert.Equal(0x0007, controller.Get16(0x04));
		Assert.Equal(1, hal.SaveCalls);
		Assert.Equal(1, hal.RestoreCalls);
		Assert.Equal(0xA5u, hal.LastRestoredState);
	}

	[Fact]
	public void InitializeDecodesSmall64BitBar()
	{
		var controller = CreateController();
		controller.Set32(0x10, 0x0000000C);
		controller.Set32(0x14, 0x00000001);
		controller.SetSizingMask(0x10, 0xFFFFF000);
		controller.SetSizingMask(0x14, uint.MaxValue);
		var configuration = CreateConfiguration(controller);

		configuration.Initialize();

		Assert.Equal(0x100000000ul, configuration.BaseAddresses[0].Address64);
		Assert.Equal(0x1000ul, configuration.BaseAddresses[0].Size64);
		Assert.True(configuration.BaseAddresses[0].Is64Bit);
		Assert.True(configuration.BaseAddresses[1].IsUpper);
	}

	[Fact]
	public void InitializeDecodes32BitMemoryPrefetchBit()
	{
		var controller = CreateController();
		controller.Set32(0x10, 0x80000008);
		controller.SetSizingMask(0x10, 0xFFFFF008);
		var configuration = CreateConfiguration(controller);

		configuration.Initialize();

		Assert.Equal(0x80000000ul, configuration.BaseAddresses[0].Address64);
		Assert.Equal(0x1000ul, configuration.BaseAddresses[0].Size64);
		Assert.True(configuration.BaseAddresses[0].Prefetchable);
		Assert.False(configuration.BaseAddresses[0].Is64Bit);
	}

	[Fact]
	public void InitializeRestoresBarsWhenCommandReadFails()
	{
		var controller = CreateController();
		controller.Set32(0x10, 0x10000000);
		controller.SetSizingMask(0x10, 0xFFFFF000);
		controller.ThrowOnReadRegister = PCIConfigurationHeader.CommandRegister;
		var hal = new InterruptTrackingHal();
		HAL.Set(hal);
		var configuration = CreateConfiguration(controller);

		Assert.Throws<InvalidOperationException>(() => configuration.Initialize());

		Assert.Equal(0x10000000u, controller.Get32(0x10));
		Assert.Equal(1, hal.RestoreCalls);
	}

	[Fact]
	public void InitializeRestoresBarsWhenInterruptRestoreFails()
	{
		var controller = CreateController();
		controller.Set16(0x04, 0x0007);
		controller.Set32(0x10, 0x10000000);
		controller.SetSizingMask(0x10, 0xFFFFF000);
		var hal = new InterruptTrackingHal { ThrowOnRestore = true };
		HAL.Set(hal);
		var configuration = CreateConfiguration(controller);

		Assert.Throws<InvalidOperationException>(() => configuration.Initialize());

		Assert.Equal(0x10000000u, controller.Get32(0x10));
		Assert.Equal(0x0007, controller.Get16(0x04));
		Assert.Equal(1, hal.RestoreCalls);
	}

	[Fact]
	public void InitializeProbesOnlyBarsPresentInHeaderType()
	{
		var controller = CreateController();
		controller.Set8(PCIConfigurationHeader.HeaderType, (byte)PCIHeaderType.PciToPciBridge);
		controller.Set32(0x18, 0x12345678);
		controller.Set32(0x1C, 0x23456789);
		controller.Set32(0x20, 0x3456789A);
		controller.Set32(0x24, 0x456789AB);
		controller.Operations.Clear();
		var configuration = CreateConfiguration(controller);

		configuration.Initialize();

		Assert.DoesNotContain(controller.Operations, operation => operation.StartsWith("w32:18:", StringComparison.Ordinal));
		Assert.DoesNotContain(controller.Operations, operation => operation.StartsWith("w32:1C:", StringComparison.Ordinal));
		Assert.DoesNotContain(controller.Operations, operation => operation.StartsWith("w32:20:", StringComparison.Ordinal));
		Assert.DoesNotContain(controller.Operations, operation => operation.StartsWith("w32:24:", StringComparison.Ordinal));
		Assert.Equal(0x12345678u, controller.Get32(0x18));
		Assert.Equal(0x23456789u, controller.Get32(0x1C));
		Assert.Equal(0x3456789Au, controller.Get32(0x20));
		Assert.Equal(0x456789ABu, controller.Get32(0x24));
	}

	[Fact]
	public void DisableDeviceClearsOnlyDecodeAndBusMasterBits()
	{
		var controller = CreateController();
		controller.Set16(0x04, 0xFFFF);
		var configuration = CreateConfiguration(controller);

		configuration.DisableDevice();

		Assert.Equal(0xFFF8, controller.Get16(0x04));
	}

	[Fact]
	public void InitializeRejectsAllOnesRawSizingMasks()
	{
		var memory32 = CreateController();
		memory32.Set32(0x10, 0x10000000);
		memory32.SetSizingMask(0x10, uint.MaxValue);
		Assert.Throws<InvalidOperationException>(() => CreateConfiguration(memory32).Initialize());

		var memory64 = CreateController();
		memory64.Set32(0x10, 0x0000000C);
		memory64.Set32(0x14, 1);
		memory64.SetSizingMask(0x10, uint.MaxValue);
		memory64.SetSizingMask(0x14, uint.MaxValue);
		Assert.Throws<InvalidOperationException>(() => CreateConfiguration(memory64).Initialize());
	}

	[Fact]
	public void CardBusUsesPrimaryStatusAndCardBusCapabilityBounds()
	{
		var controller = CreateController();
		controller.Set8(PCIConfigurationHeader.HeaderType, (byte)PCIHeaderType.CardBusBridge);
		controller.Set16(PCIConfigurationHeader.StatusRegister, (ushort)PCIStatus.Capability);
		controller.Set16(PCICardBusConfigurationHeader.SecondaryStatusRegister, 0);
		controller.Set8(PCICardBusConfigurationHeader.CapabilitiesPointer, PCICardBusConfigurationHeader.FirstCapabilityOffset);
		controller.Set8(PCICardBusConfigurationHeader.FirstCapabilityOffset, 0x09);
		controller.Set8(0x81, 0);
		var configuration = CreateConfiguration(controller);

		configuration.Initialize();

		var capability = Assert.Single(configuration.Capabilities);
		Assert.Equal(0x09, capability.Capability);
		Assert.Equal(0x80, capability.Offset);

		var invalid = CreateController();
		invalid.Set8(PCIConfigurationHeader.HeaderType, (byte)PCIHeaderType.CardBusBridge);
		invalid.Set16(PCIConfigurationHeader.StatusRegister, (ushort)PCIStatus.Capability);
		invalid.Set8(PCICardBusConfigurationHeader.CapabilitiesPointer, PCICapabilityList.FirstStandardCapabilityOffset);
		Assert.Throws<InvalidOperationException>(() => CreateConfiguration(invalid).Initialize());
	}

	[Fact]
	public void InitializeRejectsCapabilityCycle()
	{
		var controller = CreateController();
		controller.Set16(0x06, 0x10);
		controller.Set8(0x34, 0x40);
		controller.Set8(0x40, 0x01);
		controller.Set8(0x41, 0x40);
		var configuration = CreateConfiguration(controller);

		Assert.Throws<InvalidOperationException>(() => configuration.Initialize());
	}

	[Fact]
	public void InitializeRejectsUnalignedAndHeaderCapabilityPointers()
	{
		foreach (var pointer in new byte[] { 0x02, 0x3C, 0x41 })
		{
			var controller = CreateController();
			controller.Set16(0x06, 0x10);
			controller.Set8(0x34, pointer);
			var configuration = CreateConfiguration(controller);
			Assert.Throws<InvalidOperationException>(() => configuration.Initialize());
		}
	}

	[Fact]
	public void InitializeRejectsOverlongCapabilityList()
	{
		var controller = CreateController();
		controller.Set16(0x06, 0x10);
		controller.Set8(0x34, 0x40);
		for (var index = 0; index < 48; index++)
		{
			var offset = (byte)(0x40 + index * 4);
			controller.Set8(offset, 1);
			controller.Set8((byte)(offset + 1), index == 47 ? (byte)0x40 : (byte)(offset + 4));
		}
		var configuration = CreateConfiguration(controller);

		Assert.Throws<InvalidOperationException>(() => configuration.Initialize());
	}

	[Fact]
	public void LegacyRepresentabilityRejectsUpperAndWrappingBars()
	{
		var upper = new BaseAddress(AddressType.Memory, 0x100000000, 0, false, true, true);
		var highAddress = new BaseAddress(AddressType.Memory, 0x100000000, 0x1000, false, true);
		var oversized = new BaseAddress(AddressType.Memory, 0x1000, 0x100000000, false, true);
		var valid = new BaseAddress(AddressType.Memory, 0x1000, 0x1000, false, false);

		var unassigned = new BaseAddress(AddressType.Memory, 0, 0x1000, false, false);
		Assert.False(upper.IsLegacyRepresentable);
		Assert.False(unassigned.IsAssigned);
		Assert.False(unassigned.IsLegacyRepresentable);
		Assert.False(oversized.IsLegacyRepresentable);
		Assert.Equal(Mosa.Runtime.Pointer.Size == 8, highAddress.IsLegacyRepresentable);
		Assert.True(valid.IsLegacyRepresentable);
		Assert.Throws<ArgumentOutOfRangeException>(() => new BaseAddress(AddressType.Memory, 0xFFFFFFF0, 0x20, false, false));
	}

	[Fact]
	public void InitializeReadsBoundedCapabilityList()
	{
		var controller = CreateController();
		controller.Set16(0x06, 0x10);
		controller.Set8(0x34, 0x40);
		controller.Set8(0x40, 0x01);
		controller.Set8(0x41, 0x80);
		controller.Set8(0x80, 0x09);
		controller.Set8(0x81, 0x00);
		var configuration = CreateConfiguration(controller);

		configuration.Initialize();

		Assert.Equal(2, configuration.Capabilities.Length);
		Assert.Equal(0x01, configuration.Capabilities[0].Capability);
		Assert.Equal(0x40, configuration.Capabilities[0].Offset);
		Assert.Equal(0x09, configuration.Capabilities[1].Capability);
		Assert.Equal(0x80, configuration.Capabilities[1].Offset);
	}

	private static FakePciController CreateController()
	{
		var controller = new FakePciController();
		controller.Set16(0x00, 0x1AF4);
		controller.Set16(0x02, 0x1042);
		HAL.Set(new FakeHardwareAbstraction());
		return controller;
	}

	private static PCIDeviceConfiguration CreateConfiguration(FakePciController controller)
		=> new PCIDeviceConfiguration("fake", controller, 0, 1, 0);

	private sealed class InterruptTrackingHal : FakeHardwareAbstraction
	{
		public int SaveCalls { get; private set; }
		public int RestoreCalls { get; private set; }
		public uint LastRestoredState { get; private set; }

		public bool ThrowOnRestore { get; set; }

		public override uint SaveAndDisableInterrupts()
		{
			SaveCalls++;
			return 0xA5;
		}

		public override void RestoreInterrupts(uint state)
		{
			RestoreCalls++;
			LastRestoredState = state;
			if (ThrowOnRestore)
				throw new InvalidOperationException("Injected interrupt restore failure");
		}
	}
}
