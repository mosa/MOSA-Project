// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Linq;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOPciAlternateTransportTests
{
	[Fact]
	public void AlternateTransportUsesWindowsForFeaturesQueuesNotifyConfigurationAndIsr()
	{
		var fixture = CreateFixture();
		fixture.Common.SetDeviceFeatures(0, 0x12345678);
		fixture.Common.SetQueue(1, 8, 3);
		fixture.Device.Set32(0, 0xAABBCCDD);
		fixture.Isr.Set8(0, 3);
		fixture.Isr.IsrOffset = 0;

		Assert.Equal(0x12345678u, fixture.Transport.ReadDeviceFeatures(0));
		fixture.Transport.WriteDriverFeatures(1, 1);
		Assert.Equal(1u, fixture.Common.GetDriverFeatures(1));
		Assert.True(fixture.Transport.TryGetQueue(1, out var maximum, out _));
		Assert.Equal(8u, maximum);
		fixture.Transport.ConfigureQueue(1, 8, new VirtIOQueueAddresses(0x1000, 0x2000, 0x3000));
		fixture.Transport.SetQueueReady(1, true);
		fixture.Transport.Notify(1, 0);
		Assert.Equal(0xAABBCCDDu, fixture.Transport.ReadConfig32(0));
		Assert.Equal(3u, fixture.Transport.ReadInterruptStatus());
		Assert.Equal(1, fixture.Isr.IsrReads);
		Assert.Equal(1, fixture.Notify.Read16(12));

		Assert.True(fixture.Transport.TryDispose(out var error), error);
		Assert.Throws<ObjectDisposedException>(() => fixture.Transport.ReadStatus());
		Assert.Contains(fixture.Configuration.Operations, operation => operation.StartsWith("window-w", StringComparison.Ordinal));
		Assert.Contains(fixture.Configuration.Operations, operation => operation.StartsWith("window-r", StringComparison.Ordinal));
	}

	[Fact]
	public void AlternateFactoryRejectsMissingWindowWithoutTouchingDataWindow()
	{
		var configuration = CreateConfiguration(includeAlternate: false);
		configuration.Operations.Clear();

		Assert.False(VirtIOPciTransport.TryCreateAlternate(configuration, CreateBars(), new FakeVirtIOPciWait(), 16, out var transport, out var error));

		Assert.Null(transport);
		Assert.NotNull(error);
		Assert.DoesNotContain(configuration.Operations, operation => operation.StartsWith("window-", StringComparison.Ordinal));
	}

	[Fact]
	public void AlternateFactoryAcceptsAssignedIoTargetButDirectFactoryStillRejectsIt()
	{
		var configuration = CreateConfiguration(includeAlternate: true);
		AddRegions(configuration, new FakeVirtIOPciCommonRegion(0x100), new FakeVirtIOPciRegisterRegion(0x100), new FakeVirtIOPciRegisterRegion(1), new FakeVirtIOPciRegisterRegion(0x20));
		var bars = CreateBars(VirtIOPciBarKind.IO);
		var mapper = new FakeVirtIOPciRegionMapper();

		Assert.False(VirtIOPciTransport.TryCreate(configuration, bars, mapper, new FakeVirtIOPciWait(), 16, out _, out _));
		Assert.Equal(0, mapper.MapCalls);
		Assert.True(VirtIOPciTransport.TryCreateAlternate(configuration, bars, new FakeVirtIOPciWait(), 16, out var transport, out var error), error);
		Assert.Equal(4, transport.QueueCount);
		Assert.True(transport.TryDispose(out error), error);
	}

	[Fact]
	public void AlternateFactoryRejectsMalformedRequiredTargetWithoutDataAccess()
	{
		var configuration = CreateConfiguration(includeAlternate: true, malformedCommon: true);
		var operationsBefore = configuration.Operations.Count;

		Assert.False(VirtIOPciTransport.TryCreateAlternate(configuration, CreateBars(), new FakeVirtIOPciWait(), 16, out var transport, out var error));

		Assert.Null(transport);
		Assert.NotNull(error);
		Assert.DoesNotContain(configuration.Operations.Skip(operationsBefore), operation => operation.StartsWith("window-", StringComparison.Ordinal));
	}

	[Fact]
	public void NumQueuesFailureInvalidatesAlternateSession()
	{
		var fresh = CreateConfiguration(includeAlternate: true);
		AddRegions(fresh, new FakeVirtIOPciCommonRegion(0x100) { ThrowOnNumQueuesRead = true }, new FakeVirtIOPciRegisterRegion(0x100), new FakeVirtIOPciRegisterRegion(1), new FakeVirtIOPciRegisterRegion(0x20));
		fresh.Operations.Clear();

		Assert.False(VirtIOPciTransport.TryCreateAlternate(fresh, CreateBars(), new FakeVirtIOPciWait(), 16, out var transport, out var error));

		Assert.Null(transport);
		Assert.NotNull(error);
		Assert.Equal(1, fresh.Operations.Count(operation => operation.StartsWith("window-r", StringComparison.Ordinal)));
		Assert.Equal("window-r2:18", fresh.Operations.Last(operation => operation.StartsWith("window-", StringComparison.Ordinal)));
	}

	private static AlternateFixture CreateFixture()
	{
		var configuration = CreateConfiguration(includeAlternate: true);
		var common = new FakeVirtIOPciCommonRegion(0x100);
		for (ushort index = 0; index < 4; index++)
			common.SetQueue(index, 8, (ushort)index);
		var notify = new FakeVirtIOPciRegisterRegion(0x100);
		var isr = new FakeVirtIOPciRegisterRegion(1);
		var device = new FakeVirtIOPciRegisterRegion(0x20);
		AddRegions(configuration, common, notify, isr, device);
		Assert.True(VirtIOPciTransport.TryCreateAlternate(configuration, CreateBars(), new FakeVirtIOPciWait(), 16, out var transport, out var error), error);
		transport.Reset();
		Assert.Equal(0u, transport.ReadStatus());
		return new AlternateFixture(transport, configuration, common, notify, isr, device);
	}

	private static void AddRegions(FakeVirtIOPciAlternateConfigurationSpace configuration, IVirtIOPciRegisterRegion common, IVirtIOPciRegisterRegion notify, IVirtIOPciRegisterRegion isr, IVirtIOPciRegisterRegion device)
	{
		configuration.AddBar(0, common);
		configuration.AddBar(1, notify);
		configuration.AddBar(2, isr);
		configuration.AddBar(3, device);
	}

	private static FakeVirtIOPciAlternateConfigurationSpace CreateConfiguration(bool includeAlternate, bool malformedCommon = false)
	{
		var configuration = new FakeVirtIOPciAlternateConfigurationSpace(0xB0);
		configuration.Set16(0x00, 0x1AF4);
		configuration.Set16(0x02, 0x1042);
		configuration.Set16(0x06, 0x10);
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x60, 16, 1, 0, 0, 0, malformedCommon ? 8u : 0x40u);
		configuration.AddCapability(0x60, 0x80, 20, 2, 1, 0, 0, 0x100, 4);
		configuration.AddCapability(0x80, includeAlternate ? (byte)0xA0 : (byte)0xC0, 16, 3, 2, 0, 0, 1);
		if (includeAlternate)
		{
			configuration.AddAlternate(0xA0, 0xC0, 20);
			configuration.AddCapability(0xC0, 0, 16, 4, 3, 0, 0, 0x20);
		}
		else
			configuration.AddCapability(0xC0, 0, 16, 4, 3, 0, 0, 0x20);
		return configuration;
	}

	private static VirtIOPciBar[] CreateBars(VirtIOPciBarKind kind = VirtIOPciBarKind.Memory64)
	{
		var bars = new VirtIOPciBar[6];
		for (byte index = 0; index < 4; index++)
			bars[index] = new VirtIOPciBar(kind, kind == VirtIOPciBarKind.IO ? (ulong)(0xC000 + index * 0x1000) : 0x100000000ul + (ulong)index * 0x10000, 0x1000);
		return bars;
	}

	private sealed class AlternateFixture
	{
		public AlternateFixture(VirtIOPciTransport transport, FakeVirtIOPciAlternateConfigurationSpace configuration, FakeVirtIOPciCommonRegion common, FakeVirtIOPciRegisterRegion notify, FakeVirtIOPciRegisterRegion isr, FakeVirtIOPciRegisterRegion device)
		{
			Transport = transport;
			Configuration = configuration;
			Common = common;
			Notify = notify;
			Isr = isr;
			Device = device;
		}

		public VirtIOPciTransport Transport { get; }
		public FakeVirtIOPciAlternateConfigurationSpace Configuration { get; }
		public FakeVirtIOPciCommonRegion Common { get; }
		public FakeVirtIOPciRegisterRegion Notify { get; }
		public FakeVirtIOPciRegisterRegion Isr { get; }
		public FakeVirtIOPciRegisterRegion Device { get; }
	}
}
