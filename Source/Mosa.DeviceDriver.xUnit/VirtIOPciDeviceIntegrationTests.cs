// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOPciDeviceIntegrationTests
{
	[Fact]
	public void CommonDeviceInitializesQueuesAndReleasesPciMappingsAfterReset()
	{
		var fixture = CreateFixture();
		var device = new VirtIODevice(fixture.Transport, fixture.Wait, 16);
		device.Reset();
		var features = new VirtIOFeatureSet();
		features.Set(VirtIODevice.Version1Feature);
		features.Set(VirtIODevice.EventIndexFeature);

		var allocator = new FakeVirtIOMemoryAllocator();
		device.Initialize(features, current =>
		{
			current.CreateQueue(0, allocator, new FakeVirtIOMemoryOrdering());
			current.CreateQueue(1, allocator, new FakeVirtIOMemoryOrdering());
		});

		Assert.Equal(VirtIODeviceState.Active, device.State);
		Assert.Equal(1u, fixture.Common.GetDriverFeatures(1));
		Assert.Equal(2, device.Queues.Count);
		Assert.NotEqual(fixture.Common.GetQueueAddress(0, VirtIOPciCommonRegisters.QueueDescriptorLow), fixture.Common.GetQueueAddress(1, VirtIOPciCommonRegisters.QueueDescriptorLow));
		device.Notify(0);
		Assert.Contains("w16:0:0", fixture.Notify.Operations);

		device.Dispose();
		Assert.Empty(device.Queues);
		Assert.True(fixture.Transport.TryDispose(out var error), error);
		Assert.True(fixture.Mapper.Session.Disposed);
	}

	private static Fixture CreateFixture()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set16(0x00, 0x1AF4);
		configuration.Set16(0x02, 0x1042);
		configuration.Set16(0x06, 0x10);
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x60, 16, 1, 0, 0, 0x100, 0x40);
		configuration.AddCapability(0x60, 0x80, 20, 2, 0, 0, 0x200, 0x100, 4);
		configuration.AddCapability(0x80, 0xA0, 16, 3, 0, 0, 0x300, 1);
		configuration.AddCapability(0xA0, 0, 16, 4, 0, 0, 0x400, 0x20);
		var common = new FakeVirtIOPciCommonRegion(0x100);
		common.SetQueue(0, 8, 0);
		common.SetQueue(1, 8, 1);
		common.SetDeviceFeatures(0, 1u << (int)VirtIODevice.EventIndexFeature);
		common.SetDeviceFeatures(1, 1);
		var notify = new FakeVirtIOPciRegisterRegion(0x100);
		var mapper = new FakeVirtIOPciRegionMapper();
		mapper.Add(VirtIOPciCapabilityType.Common, common);
		mapper.Add(VirtIOPciCapabilityType.Notify, notify);
		mapper.Add(VirtIOPciCapabilityType.ISR, new FakeVirtIOPciRegisterRegion(1));
		mapper.Add(VirtIOPciCapabilityType.Device, new FakeVirtIOPciRegisterRegion(0x20));
		var wait = new FakeVirtIOPciWait();
		var bars = new VirtIOPciBar[6];
		bars[0] = new VirtIOPciBar(VirtIOPciBarKind.Memory64, 0x100000000, 0x1000);
		Assert.True(VirtIOPciTransport.TryCreate(configuration, bars, mapper, wait, 16, out var transport, out var error), error);
		return new Fixture(transport, common, notify, mapper, wait);
	}

	private sealed class Fixture
	{
		public Fixture(VirtIOPciTransport transport, FakeVirtIOPciCommonRegion common, FakeVirtIOPciRegisterRegion notify, FakeVirtIOPciRegionMapper mapper, FakeVirtIOPciWait wait)
		{
			Transport = transport;
			Common = common;
			Notify = notify;
			Mapper = mapper;
			Wait = wait;
		}

		public VirtIOPciTransport Transport { get; }
		public FakeVirtIOPciCommonRegion Common { get; }
		public FakeVirtIOPciRegisterRegion Notify { get; }
		public FakeVirtIOPciRegionMapper Mapper { get; }
		public FakeVirtIOPciWait Wait { get; }
	}
}
