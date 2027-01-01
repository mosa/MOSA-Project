// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOPciCapabilityTests
{
	[Fact]
	public void ParsesDirectCapabilitiesAndSkipsUnsupportedLayouts()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x60, 16, 1, 0, 0, 0x100, 0x40);
		configuration.AddCapability(0x60, 0x80, 20, 2, 0, 0, 0x200, 0x100, 4);
		configuration.AddCapability(0x80, 0xA0, 20, 5, 0, 0, 0, 4, 0x11223344);
		configuration.AddCapability(0xA0, 0xC0, 6, 9, 0, 0, 0, 0);
		configuration.AddCapability(0xC0, 0, 24, 8, 0, 7, 0x300, 0x100, 1, 2);

		var capabilities = VirtIOPciCapabilities.Parse(configuration, CreateBars(0x300000400), 0x10);

		Assert.Equal(3, capabilities.Count);
		Assert.Equal(VirtIOPciCapabilityType.Common, capabilities[0].Type);
		Assert.Equal(4u, capabilities[1].NotifyMultiplier);
		Assert.True(capabilities[1].HasNotifyMultiplier);
		var shared = Assert.Single(capabilities, capability => capability.Type == VirtIOPciCapabilityType.SharedMemory);
		Assert.Equal(0x100000300ul, shared.Offset);
		Assert.Equal(0x200000100ul, shared.Length);
		Assert.Equal(7, shared.Id);
	}

	[Fact]
	public void DisabledCapabilityStatusDoesNotReadPointer()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 2);

		var capabilities = VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0);

		Assert.Empty(capabilities);
		Assert.Empty(configuration.Operations);
	}

	[Theory]
	[InlineData(2)]
	[InlineData(0x3C)]
	[InlineData(0xFD)]
	public void RejectsInvalidCapabilityPointers(byte pointer)
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, pointer);

		Assert.Throws<InvalidOperationException>(() => VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0x10));
	}

	[Fact]
	public void RejectsCapabilityCycles()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x40, 16, 1, 0, 0, 0, 0x40);

		Assert.Throws<InvalidOperationException>(() => VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0x10));
	}

	[Fact]
	public void RejectsCapabilityBeyondConfigurationSpace()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0xF0);
		configuration.AddCapability(0xF0, 0, 32, 1, 0, 0, 0, 0x40);

		Assert.Throws<InvalidOperationException>(() => VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0x10));
	}

	[Fact]
	public void SkipsReservedTypesAndBarsButReportsOutOfRangeStructures()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x60, 16, 6, 0, 0, 0, 0x40);
		configuration.AddCapability(0x60, 0x80, 16, 1, 6, 0, 0, 0x40);
		configuration.AddCapability(0x80, 0xA0, 16, 1, 0, 0, 0xFF0, 0x40);
		configuration.AddCapability(0xA0, 0, 16, 1, 0, 0, 0x100, 0x40);

		var capabilities = VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0x10);

		Assert.Equal(2, capabilities.Count);
		Assert.False(capabilities[0].IsUsable);
		Assert.NotNull(capabilities[0].ValidationError);
		var capability = capabilities[1];
		Assert.Equal(0xA0u, capability.CapabilityOffset);
		Assert.Same(capability, VirtIOPciCapabilities.FindFirst(capabilities, CreateBars(0x1000), VirtIOPciCapabilityType.Common));
	}

	[Fact]
	public void ShortRecognizedCapabilityIsReportedWithoutOutOfRangeReads()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		configuration.Set8(0x40, VirtIOPciCapabilities.VendorCapabilityID);
		configuration.Set8(0x41, 0);
		configuration.Set8(0x42, 4);
		configuration.Set8(0x43, (byte)VirtIOPciCapabilityType.Common);
		var bars = CreateBars(0x1000);

		var capabilities = VirtIOPciCapabilities.Parse(configuration, bars, 0x10);

		var capability = Assert.Single(capabilities);
		Assert.False(capability.IsUsable);
		Assert.NotNull(capability.ValidationError);
	}

	[Fact]
	public void FindFirstSkipsMalformedAndUnsupportedInstances()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x60, 16, 1, 0, 0, 0xFF0, 0x40);
		configuration.AddCapability(0x60, 0x80, 16, 1, 0, 0, 0x101, 0x40);
		configuration.AddCapability(0x80, 0, 16, 1, 0, 0, 0x100, 0x40);
		var bars = CreateBars(0x1000);
		var capabilities = VirtIOPciCapabilities.Parse(configuration, bars, 0x10);

		var selected = VirtIOPciCapabilities.FindFirst(capabilities, bars, VirtIOPciCapabilityType.Common, 0x40, 4);

		Assert.NotNull(selected);
		Assert.Equal(0x80u, selected.CapabilityOffset);
	}

	[Fact]
	public void RejectsCapabilityListAtTraversalBound()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		for (var index = 0; index < 48; index++)
		{
			var offset = 0x40u + (uint)index * 4;
			configuration.Set8(offset, 1);
			configuration.Set8(offset + 1, index == 47 ? (byte)0x40 : (byte)(offset + 4));
		}

		Assert.Throws<InvalidOperationException>(() => VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0x10));
	}

	[Fact]
	public void AcceptsMaximumBoundedCapabilityList()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		for (var index = 0; index < 48; index++)
		{
			var offset = 0x40u + (uint)index * 4;
			configuration.Set8(offset, 1);
			configuration.Set8(offset + 1, index == 47 ? (byte)0 : (byte)(offset + 4));
		}

		Assert.Empty(VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0x10));
	}

	private static VirtIOPciBar[] CreateBars(ulong size)
	{
		var bars = new VirtIOPciBar[6];
		bars[0] = new VirtIOPciBar(VirtIOPciBarKind.Memory64, 0x100000000, size);
		return bars;
	}
}
