// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class MMIODeviceServiceTests
{
	[Fact]
	public void InventoryMatchesDriverAndPreservesConfigurationAndResources()
	{
		var configuration = new MMIODeviceConfiguration(0x10000, 0x200, "virtio0", "test", polling: true);
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry
		{
			Name = "block",
			DeviceID = 2,
			VendorID = 0x1AF4,
			MatchVendorID = true,
			Factory = () => new OnlineDriver()
		});

		fixture.AddService(mmio);

		var device = Assert.Single(devices.GetAllDevices(DeviceBusType.MMIO));
		Assert.Equal(DeviceStatus.Online, device.Status);
		Assert.Same(configuration, device.Configuration);
		Assert.Equal(0x10000ul, device.Resources.AddressRegions[0].Address.ToUInt64());
		Assert.Equal(0x200u, device.Resources.AddressRegions[0].Size);
		Assert.False(device.Resources.HasInterrupt);
		Assert.Single(mmio.AcceptedDevices);
	}

	[Fact]
	public void DeferredDeviceIsPendingAndCanBeStartedExplicitly()
	{
		var configuration = new MMIODeviceConfiguration(0x20000, 0x200, "virtio0", "test", polling: true);
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry
		{
			DeviceID = 2,
			AutoStart = false,
			Factory = () => new OnlineDriver()
		});

		fixture.AddService(mmio);

		Assert.Empty(devices.GetAllDevices());
		var pending = Assert.Single(devices.GetPendingDevices());
		Assert.Same(configuration, pending.Configuration);
		devices.Start(pending);
		Assert.Equal(DeviceStatus.Online, pending.Status);
		Assert.Empty(devices.GetPendingDevices());
		Assert.Single(devices.GetAllDevices());
		Assert.Throws<InvalidOperationException>(() => devices.Start(pending));
	}

	[Fact]
	public void DuplicateOverlapInvalidAndPlaceholderEntriesDoNotCreateDevices()
	{
		var first = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", polling: true);
		var duplicate = new MMIODeviceConfiguration(0x1000, 0x200, "duplicate", "test", polling: true);
		var overlap = new MMIODeviceConfiguration(0x1100, 0x200, "overlap", "test", polling: true);
		var invalid = new MMIODeviceConfiguration(ulong.MaxValue, 2, "invalid", "test", polling: true);
		var missingID = new MMIODeviceConfiguration(0x3000, 0x200, "", "test", polling: true);
		var placeholder = new MMIODeviceConfiguration(0x4000, 0x200, "placeholder", "test", polling: true);
		var valid = new MMIODeviceConfiguration(0x5000, 0x200, "valid", "test", polling: true);
		var reader = new FakeIdentityReader(null, 0, 0);
		reader.Set(first, 2, 0x1AF4);
		reader.Set(duplicate, 2, 0x1AF4);
		reader.Set(overlap, 2, 0x1AF4);
		reader.Set(placeholder, 0, 0x1AF4);
		reader.Set(valid, 1, 0x1AF4);
		var fixture = CreateFixture(new[] { first, duplicate, overlap, invalid, missingID, placeholder, valid }, reader, out var devices, out var mmio);

		fixture.AddService(mmio);

		Assert.Equal(3, reader.ReadCount);
		Assert.Equal(3, mmio.AcceptedDevices.Count);
		var created = devices.GetAllDevices();
		Assert.Equal(2, created.Count);
		Assert.Same(first, created[0].Configuration);
		Assert.Same(valid, created[1].Configuration);
		Assert.All(created, device =>
		{
			Assert.Null(device.DeviceDriver);
			Assert.Equal(DeviceStatus.NotFound, device.Status);
		});
	}

	[Fact]
	public void IdentityFailureDoesNotPreventLaterInventoryEntries()
	{
		var first = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", polling: true);
		var second = new MMIODeviceConfiguration(0x2000, 0x200, "second", "test", polling: true);
		var reader = new FakeIdentityReader(null, 0, 0);
		reader.Set(first, 2, 0x1AF4, false);
		reader.Set(second, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { first, second }, reader, out var devices, out var mmio);

		fixture.AddService(mmio);

		var device = Assert.Single(devices.GetAllDevices());
		Assert.Same(second, device.Configuration);
	}

	[Fact]
	public void AmbiguousDriverMatchIsNotStarted()
	{
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", polling: true);
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry { DeviceID = 2, Factory = () => new OnlineDriver() });
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry { DeviceID = 2, Factory = () => new OnlineDriver() });

		fixture.AddService(mmio);

		Assert.Empty(devices.GetAllDevices());
		Assert.Empty(devices.GetPendingDevices());
	}

	[Fact]
	public void UnsupportedInterruptIDIsNotTruncatedToIRQZero()
	{
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", new InterruptDescriptor(byte.MaxValue + 1u));
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry { DeviceID = 2, Factory = () => new OnlineDriver() });

		fixture.AddService(mmio);

		var device = Assert.Single(devices.GetAllDevices());
		Assert.Equal(DeviceStatus.Error, device.Status);
		Assert.True(device.Resources.HasInterrupt);
		Assert.False(device.Resources.CanRouteInterrupt);
		var driver = (OnlineDriver)device.DeviceDriver;
		Assert.Equal(0, driver.LifecycleCallCount);
		Assert.Equal(0, driver.InterruptCount);
		devices.ProcessInterrupt(0);
		Assert.Equal(0, ((OnlineDriver)device.DeviceDriver).InterruptCount);
	}

	[Fact]
	public void InterruptOutsideDispatcherRangeIsNotRegistered()
	{
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", new InterruptDescriptor(DeviceService.MaxInterrupts));
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry { DeviceID = 2, Factory = () => new OnlineDriver() });

		fixture.AddService(mmio);

		var device = Assert.Single(devices.GetAllDevices());
		Assert.Equal(DeviceStatus.Error, device.Status);
		Assert.True(device.Resources.HasInterrupt);
		Assert.Equal(DeviceService.MaxInterrupts, device.Resources.Interrupt.Value.GlobalSystemInterrupt);
		Assert.Equal(0, ((OnlineDriver)device.DeviceDriver).LifecycleCallCount);
		devices.ProcessInterrupt(0);
		Assert.Equal(0, ((OnlineDriver)device.DeviceDriver).InterruptCount);
	}

	[Fact]
	public void ExplicitPollingAllowsOnlineWithoutRoutingDescribedInterrupt()
	{
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", new InterruptDescriptor(byte.MaxValue + 1u), polling: true);
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry { DeviceID = 2, Factory = () => new OnlineDriver() });

		fixture.AddService(mmio);

		var device = Assert.Single(devices.GetAllDevices());
		Assert.Equal(DeviceStatus.Online, device.Status);
		Assert.False(device.Resources.HasInterrupt);
		devices.ProcessInterrupt(0);
		Assert.Equal(0, ((OnlineDriver)device.DeviceDriver).InterruptCount);
	}

	[Fact]
	public void MissingRequiredInterruptFailsInsteadOfGoingOnline()
	{
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test");
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry { DeviceID = 2, Factory = () => new OnlineDriver() });

		fixture.AddService(mmio);

		Assert.Empty(devices.GetAllDevices());
		Assert.Empty(devices.GetPendingDevices());
		Assert.Empty(mmio.AcceptedDevices);
	}

	[Fact]
	public void ThrowingFactoryProducesTerminalErrorDevice()
	{
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", polling: true);
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		devices.RegisterDeviceDriver(new MMIODeviceDriverRegistryEntry
		{
			DeviceID = 2,
			Factory = () => throw new InvalidOperationException("expected")
		});

		fixture.AddService(mmio);

		var device = Assert.Single(devices.GetAllDevices());
		Assert.Equal(DeviceStatus.Error, device.Status);
		Assert.Null(device.DeviceDriver);
	}

	[Fact]
	public void AcceptedDeviceSnapshotCannotMutateServiceInventory()
	{
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "first", "test", polling: true);
		var reader = new FakeIdentityReader(configuration, 2, 0x1AF4);
		var fixture = CreateFixture(new[] { configuration }, reader, out var devices, out var mmio);
		fixture.AddService(mmio);

		var snapshot = (MMIODeviceConfiguration[])mmio.AcceptedDevices;
		snapshot[0] = null;

		Assert.Same(configuration, mmio.AcceptedDevices[0]);
	}

	[Fact]
	public void OutOfRangeInterruptDispatchIsIgnored()
	{
		var fixture = CreateFixture(Array.Empty<MMIODeviceConfiguration>(), new FakeIdentityReader(null, 0, 0), out var devices, out _);
		devices.ProcessInterrupt(byte.MaxValue);
		Assert.Empty(devices.GetAllDevices());
	}

	private static ServiceManager CreateFixture(IReadOnlyList<MMIODeviceConfiguration> configurations, FakeIdentityReader reader, out DeviceService devices, out MMIODeviceService mmio)
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		devices = new DeviceService();
		mmio = new MMIODeviceService(new FakeInventory(configurations), reader);
		manager.AddService(devices);
		return manager;
	}

	private sealed class FakeInventory : IMMIOPlatformInventory
	{
		private readonly IReadOnlyList<MMIODeviceConfiguration> configurations;

		public FakeInventory(IReadOnlyList<MMIODeviceConfiguration> configurations) => this.configurations = configurations;

		public IReadOnlyList<MMIODeviceConfiguration> GetDevices() => configurations;
	}

	private sealed class FakeIdentityReader : IMMIODeviceIdentityReader
	{
		private readonly List<MMIODeviceConfiguration> configurations = new List<MMIODeviceConfiguration>();
		private readonly List<uint> deviceIDs = new List<uint>();
		private readonly List<uint> vendorIDs = new List<uint>();
		private readonly List<bool> results = new List<bool>();

		public FakeIdentityReader(MMIODeviceConfiguration configuration, uint deviceID, uint vendorID)
		{
			if (configuration != null)
				Set(configuration, deviceID, vendorID);
		}

		public int ReadCount { get; private set; }

		public void Set(MMIODeviceConfiguration configuration, uint deviceID, uint vendorID, bool result = true)
		{
			configurations.Add(configuration);
			deviceIDs.Add(deviceID);
			vendorIDs.Add(vendorID);
			results.Add(result);
		}

		public bool TryReadIdentity(MMIODeviceConfiguration configuration, out uint deviceID, out uint vendorID)
		{
			ReadCount++;
			var index = configurations.IndexOf(configuration);
			if (index < 0)
				throw new InvalidOperationException("Unexpected identity read");
			deviceID = deviceIDs[index];
			vendorID = vendorIDs[index];
			return results[index];
		}
	}

	private sealed class OnlineDriver : BaseDeviceDriver
	{
		public int InterruptCount { get; private set; }

		public int LifecycleCallCount { get; private set; }

		public override void Setup(Device device)
		{
			LifecycleCallCount++;
			base.Setup(device);
		}

		public override void Initialize()
		{
			LifecycleCallCount++;
			Device.Name = "online";
		}

		public override void Probe()
		{
			LifecycleCallCount++;
			Device.Status = DeviceStatus.Available;
		}

		public override void Start()
		{
			LifecycleCallCount++;
			Device.Status = DeviceStatus.Online;
		}

		public override bool OnInterrupt()
		{
			InterruptCount++;
			return true;
		}
	}
}
