// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOPciTransportTests
{
	[Fact]
	public void IdentityAcceptsOnlyModernNonzeroDeviceIDs()
	{
		Assert.True(VirtIOPciTransport.TryGetDeviceID(0x1AF4, 0x1041, out var deviceID, out var error));
		Assert.Equal(1u, deviceID);
		Assert.Null(error);
		Assert.True(VirtIOPciTransport.TryGetDeviceID(0x1AF4, 0x107F, out deviceID, out _));
		Assert.Equal(0x3Fu, deviceID);
		Assert.False(VirtIOPciTransport.TryGetDeviceID(0x1AF4, 0x1040, out _, out error));
		Assert.NotNull(error);
		Assert.False(VirtIOPciTransport.TryGetDeviceID(0x1AF4, 0x1000, out _, out _));
		Assert.False(VirtIOPciTransport.TryGetDeviceID(0x1234, 0x1041, out _, out _));
		Assert.False(VirtIOPciTransport.TryGetDeviceID(0x1AF4, 0x1080, out _, out _));
	}

	[Fact]
	public void FeatureSelectorsUseNatural32BitAccesses()
	{
		var fixture = CreateFixture();
		fixture.Common.SetDeviceFeatures(0, 0x12345678);
		fixture.Common.SetDeviceFeatures(1, 1);

		Assert.Equal(0x12345678u, fixture.Transport.ReadDeviceFeatures(0));
		Assert.Equal(1u, fixture.Transport.ReadDeviceFeatures(1));
		fixture.Transport.WriteDriverFeatures(1, 1);

		Assert.Equal(1u, fixture.Common.GetDriverFeatures(1));
		Assert.Contains("w32:0:00000001", fixture.Common.Operations);
		Assert.Contains("w32:8:00000001", fixture.Common.Operations);
		Assert.Contains("w32:12:00000001", fixture.Common.Operations);
		Assert.DoesNotContain("w8:12:1", fixture.Common.Operations);
		Assert.DoesNotContain("w16:12:1", fixture.Common.Operations);
	}

	[Fact]
	public void QueueConfigurationUses16BitControlsAndSeparateAddressDwords()
	{
		var fixture = CreateFixture();
		fixture.Common.SetQueue(2, 8, 3);
		var addresses = new VirtIOQueueAddresses(0x100000010, 0x200000020, 0x300000040);

		Assert.True(fixture.Transport.TryGetQueue(2, out var maximum, out var ready));
		Assert.Equal(8u, maximum);
		Assert.False(ready);
		fixture.Transport.ConfigureQueue(2, 8, addresses);
		fixture.Transport.SetQueueReady(2, true);

		Assert.Equal(2, fixture.Common.GetSelectedQueue());
		Assert.Equal(0x100000010ul, fixture.Common.GetQueueAddress(2, VirtIOPciCommonRegisters.QueueDescriptorLow));
		Assert.Equal(0x200000020ul, fixture.Common.GetQueueAddress(2, VirtIOPciCommonRegisters.QueueDriverLow));
		Assert.Equal(0x300000040ul, fixture.Common.GetQueueAddress(2, VirtIOPciCommonRegisters.QueueDeviceLow));
		Assert.Contains("w16:28:1", fixture.Common.Operations);
		Assert.True(fixture.Transport.TryGetQueue(2, out _, out ready));
		Assert.True(ready);
		Assert.Throws<InvalidOperationException>(() => fixture.Transport.ConfigureQueue(2, 8, addresses));
		Assert.Throws<NotSupportedException>(() => fixture.Transport.SetQueueReady(2, false));
		Assert.DoesNotContain("w16:28:0", fixture.Common.Operations);
	}

	[Fact]
	public void MissingQueueAndRejectedEnableFailClosed()
	{
		var fixture = CreateFixture();
		Assert.False(fixture.Transport.TryGetQueue(4, out var maximum, out _));
		Assert.Equal(0u, maximum);
		fixture.Common.SetQueue(1, 0, 0);
		Assert.False(fixture.Transport.TryGetQueue(1, out _, out _));
		fixture.Common.RejectQueueEnable = true;
		Assert.Throws<InvalidOperationException>(() => fixture.Transport.SetQueueReady(0, true));
	}

	[Fact]
	public void NotificationUsesCheckedMultiplierAnd16BitWrite()
	{
		var fixture = CreateFixture(notifyMultiplier: 4, notifyLength: 0x20);
		fixture.Common.SetQueue(1, 8, 3);
		fixture.Transport.ConfigureQueue(1, 8, new VirtIOQueueAddresses(0x1000, 0x2000, 0x3000));
		fixture.Transport.SetQueueReady(1, true);

		fixture.Transport.Notify(1, 0);

		Assert.Contains("w16:12:1", fixture.Notify.Operations);
		Assert.Throws<NotSupportedException>(() => fixture.Transport.Notify(1, 1));
	}

	[Fact]
	public void NotificationOutsideCapabilityIsRejectedBeforeWrite()
	{
		var fixture = CreateFixture(notifyMultiplier: 4, notifyLength: 8);
		fixture.Common.SetQueue(0, 8, 3);
		fixture.Transport.ConfigureQueue(0, 8, new VirtIOQueueAddresses(0x1000, 0x2000, 0x3000));
		fixture.Transport.SetQueueReady(0, true);
		fixture.Notify.Operations.Clear();

		Assert.Throws<InvalidOperationException>(() => fixture.Transport.Notify(0, 0));

		Assert.Empty(fixture.Notify.Operations);
	}

	[Fact]
	public void ConfigurationUsesCapabilityRelativeNaturalWidthsAndBounds()
	{
		var fixture = CreateFixture();
		fixture.Device.Set8(0, 0x12);
		fixture.Device.Set16(2, 0x3456);
		fixture.Device.Set32(4, 0x789ABCDE);
		fixture.Device.Set32(8, 0x01234567);

		Assert.Equal(0x12, fixture.Transport.ReadConfig8(0));
		Assert.Equal(0x3456, fixture.Transport.ReadConfig16(2));
		Assert.Equal(0x789ABCDEu, fixture.Transport.ReadConfig32(4));
		Assert.Equal(0x01234567789ABCDEul, fixture.Transport.ReadConfig64(4));
		Assert.Throws<ArgumentException>(() => fixture.Transport.ReadConfig16(1));
		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Transport.ReadConfig32(28));
		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Transport.ReadConfig32(32));
	}

	[Fact]
	public void GenerationCheckedConfigurationUses8BitGeneration()
	{
		var fixture = CreateFixture();
		fixture.Common.Set8(VirtIOPciCommonRegisters.ConfigGeneration, 7);
		fixture.Device.Set32(0, 0xAABBCCDD);

		Assert.True(VirtIOConfiguration.TryReadUInt32(fixture.Transport, 0, out var value));

		Assert.Equal(0xAABBCCDDu, value);
		Assert.Contains($"r8:{VirtIOPciCommonRegisters.ConfigGeneration}", fixture.Common.Operations);
	}

	[Fact]
	public void IsrReadClearsAndSoftwareRetainsOnlyUnacknowledgedBits()
	{
		var fixture = CreateFixture();
		fixture.Isr.Set8(0, 3);
		fixture.Isr.IsrOffset = 0;

		Assert.Equal(3u, fixture.Transport.ReadInterruptStatus());
		Assert.Equal(1, fixture.Isr.IsrReads);
		fixture.Transport.AcknowledgeInterrupt(1);
		Assert.Equal(2u, fixture.Transport.ReadInterruptStatus());
		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Transport.AcknowledgeInterrupt(1));
		fixture.Transport.AcknowledgeInterrupt(2);
		fixture.Transport.AcknowledgeInterrupt(0);
		Assert.Equal(0, fixture.Isr.Read8(0));
		Assert.Equal(3, fixture.Isr.IsrReads);
	}

	[Fact]
	public void ResetUses8BitStatusAndInvalidatesQueueSelection()
	{
		var fixture = CreateFixture();
		fixture.Transport.TryGetQueue(1, out _, out _);
		fixture.Common.Operations.Clear();

		fixture.Transport.Reset();
		Assert.Throws<InvalidOperationException>(() => fixture.Transport.TryGetQueue(1, out _, out _));
		Assert.Equal(0u, fixture.Transport.ReadStatus());
		fixture.Transport.TryGetQueue(1, out _, out _);

		Assert.Contains("w8:20:0", fixture.Common.Operations);
		Assert.Equal(1, Count(fixture.Common.Operations, "w16:22:1"));
		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Transport.WriteStatus(0x100));
	}

	[Fact]
	public void CreationRejectsUnsupportedBarsAndMissingCapabilities()
	{
		var configuration = CreateConfiguration();
		var bars = CreateBars(VirtIOPciBarKind.IO);
		var mapper = new FakeVirtIOPciRegionMapper();

		Assert.False(VirtIOPciTransport.TryCreate(configuration, bars, mapper, new FakeVirtIOPciWait(), 16, out var transport, out var error));

		Assert.Null(transport);
		Assert.NotNull(error);
		Assert.Equal(0, mapper.MapCalls);
	}

	private static Fixture CreateFixture(uint notifyMultiplier = 4, uint notifyLength = 0x100)
	{
		var configuration = CreateConfiguration(notifyMultiplier, notifyLength);
		var common = new FakeVirtIOPciCommonRegion(0x100);
		common.SetQueue(0, 8, 0);
		common.SetQueue(1, 8, 1);
		common.SetQueue(2, 8, 2);
		common.SetQueue(3, 8, 3);
		var notify = new FakeVirtIOPciRegisterRegion(notifyLength);
		var isr = new FakeVirtIOPciRegisterRegion(1);
		var device = new FakeVirtIOPciRegisterRegion(0x20);
		var mapper = new FakeVirtIOPciRegionMapper();
		mapper.Add(VirtIOPciCapabilityType.Common, common);
		mapper.Add(VirtIOPciCapabilityType.Notify, notify);
		mapper.Add(VirtIOPciCapabilityType.ISR, isr);
		mapper.Add(VirtIOPciCapabilityType.Device, device);
		Assert.True(VirtIOPciTransport.TryCreate(configuration, CreateBars(VirtIOPciBarKind.Memory64), mapper, new FakeVirtIOPciWait(), 16, out var transport, out var error), error);
		transport.Reset();
		Assert.Equal(0u, transport.ReadStatus());
		return new Fixture(transport, common, notify, isr, device, mapper);
	}

	private static FakeVirtIOPciConfigurationSpace CreateConfiguration(uint notifyMultiplier = 4, uint notifyLength = 0x100)
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set16(0x00, 0x1AF4);
		configuration.Set16(0x02, 0x1042);
		configuration.Set16(0x06, 0x10);
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x60, 16, 1, 0, 0, 0x100, 0x40);
		configuration.AddCapability(0x60, 0x80, 20, 2, 0, 0, 0x200, notifyLength, notifyMultiplier);
		configuration.AddCapability(0x80, 0xA0, 16, 3, 0, 0, 0x300, 1);
		configuration.AddCapability(0xA0, 0, 16, 4, 0, 0, 0x400, 0x1E);
		return configuration;
	}

	private static VirtIOPciBar[] CreateBars(VirtIOPciBarKind kind)
	{
		var bars = new VirtIOPciBar[6];
		var address = kind == VirtIOPciBarKind.IO ? 0xC000ul : 0x100000000ul;
		bars[0] = new VirtIOPciBar(kind, address, 0x1000);
		return bars;
	}

	private static int Count(System.Collections.Generic.List<string> values, string expected)
	{
		var count = 0;
		foreach (var value in values)
			if (value == expected)
				count++;
		return count;
	}

	private sealed class Fixture
	{
		public Fixture(VirtIOPciTransport transport, FakeVirtIOPciCommonRegion common, FakeVirtIOPciRegisterRegion notify, FakeVirtIOPciRegisterRegion isr, FakeVirtIOPciRegisterRegion device, FakeVirtIOPciRegionMapper mapper)
		{
			Transport = transport;
			Common = common;
			Notify = notify;
			Isr = isr;
			Device = device;
			Mapper = mapper;
		}

		public VirtIOPciTransport Transport { get; }
		public FakeVirtIOPciCommonRegion Common { get; }
		public FakeVirtIOPciRegisterRegion Notify { get; }
		public FakeVirtIOPciRegisterRegion Isr { get; }
		public FakeVirtIOPciRegisterRegion Device { get; }
		public FakeVirtIOPciRegionMapper Mapper { get; }
	}
}
