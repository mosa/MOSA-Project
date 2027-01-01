// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Services;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class DeviceFrameworkTests
{
	[Fact]
	public void DeviceStartUsesStructuredDiagnosticRecords()
	{
		var hal = new RecordingHardwareAbstraction();
		HAL.Set(hal);
		var manager = new ServiceManager();
		var service = new DeviceService();
		manager.AddService(service);

		var device = service.Initialize(new OnlineDriver(), null);

		Assert.Contains(("D", "device", "driver.initialized", "name", "online"), hal.Records);
		Assert.Contains(("D", "device", "start.complete", "name", "online", "status", (ulong)DeviceStatus.Online), hal.StatusRecords);
		Assert.Empty(hal.LegacyRecords);
		Assert.Equal(DeviceStatus.Online, device.Status);
	}

	[Fact]
	public void DeviceFailureUsesStructuredDiagnosticRecord()
	{
		var hal = new RecordingHardwareAbstraction();
		HAL.Set(hal);
		var manager = new ServiceManager();
		var service = new DeviceService();
		manager.AddService(service);

		var device = service.Initialize(new ThrowingDriver(), null);

		Assert.Contains(("E", "device", "driver.failed", "message", "expected"), hal.Records);
		Assert.Contains(("D", "device", "start.complete", "name", device.Name, "status", (ulong)DeviceStatus.Error), hal.StatusRecords);
		Assert.Empty(hal.LegacyRecords);
		Assert.Equal(DeviceStatus.Error, device.Status);
	}

	[Fact]
	public void FailedDriverEmitsErrorNotStart()
	{
		var hal = new FakeHardwareAbstraction();
		HAL.Set(hal);
		var manager = new ServiceManager();
		var service = new DeviceService();
		var observer = new EventObserver();
		manager.AddService(observer);
		manager.AddService(service);
		var device = service.Initialize(new ThrowingDriver(), null);

		Assert.Equal(DeviceStatus.Error, device.Status);
		Assert.Equal(ServiceEventType.Error, observer.LastEvent.ServiceEventType);
		Assert.DoesNotContain(observer.Events, item => item.ServiceEventType == ServiceEventType.Start);
	}

	[Fact]
	public void DeferredDeviceCanBeStartedOnce()
	{
		var hal = new FakeHardwareAbstraction();
		HAL.Set(hal);
		var manager = new ServiceManager();
		var service = new DeviceService();
		manager.AddService(service);
		var device = service.Initialize(new OnlineDriver(), null, false);

		Assert.Empty(service.GetAllDevices());
		service.Start(device);
		Assert.Equal(DeviceStatus.Online, device.Status);
		Assert.Single(service.GetAllDevices());
		Assert.Throws<InvalidOperationException>(() => service.Start(device));
	}

	[Fact]
	public void PollingDeviceDoesNotRegisterInterruptZero()
	{
		var hal = new FakeHardwareAbstraction();
		HAL.Set(hal);
		var manager = new ServiceManager();
		var service = new DeviceService();
		manager.AddService(service);
		var resources = new HardwareResources(new List<IOPortRegion>(), new List<AddressRegion>(), (InterruptDescriptor?)null);
		var device = service.Initialize(new OnlineDriver(), null, true, null, resources);

		service.ProcessInterrupt(0);

		Assert.Equal(DeviceStatus.Online, device.Status);
		Assert.False(resources.HasInterrupt);
		Assert.Equal(0, ((OnlineDriver)device.DeviceDriver).InterruptCount);
	}

	[Fact]
	public void ExplicitLegacyIRQZeroRemainsSupported()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		var service = new DeviceService();
		manager.AddService(service);
		var resources = new HardwareResources(new List<IOPortRegion>(), new List<AddressRegion>(), 0);
		var device = service.Initialize(new OnlineDriver(), null, true, null, resources);

		service.ProcessInterrupt(0);

		Assert.True(resources.HasInterrupt);
		Assert.True(resources.CanRouteInterrupt);
		Assert.Equal(1, ((OnlineDriver)device.DeviceDriver).InterruptCount);
	}

	[Fact]
	public void RegistryPollingOptOutDoesNotRegisterIRQZero()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		var service = new DeviceService();
		var entry = new Mosa.DeviceSystem.Framework.Generic.GenericDeviceDriverRegistryEntry
		{
			HasIRQ = false,
			Factory = () => new OnlineDriver()
		};
		service.RegisterDeviceDriver(entry);
		manager.AddService(service);

		var device = Assert.Single(service.GetAllDevices());
		service.ProcessInterrupt(0);

		Assert.False(device.Resources.HasInterrupt);
		Assert.Equal(0, ((OnlineDriver)device.DeviceDriver).InterruptCount);
	}

	[Fact]
	public void GenericRegistryHonorsDeferredStart()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		var service = new DeviceService();
		service.RegisterDeviceDriver(new Mosa.DeviceSystem.Framework.Generic.GenericDeviceDriverRegistryEntry
		{
			AutoStart = false,
			HasIRQ = false,
			Factory = () => new OnlineDriver()
		});
		manager.AddService(service);

		Assert.Empty(service.GetAllDevices());
		var pending = Assert.Single(service.GetPendingDevices());
		service.Start(pending);
		Assert.Equal(DeviceStatus.Online, pending.Status);
	}

	[Fact]
	public void ISARegistryHonorsDeferredStart()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var manager = new ServiceManager();
		var service = new DeviceService();
		service.RegisterDeviceDriver(new Mosa.DeviceSystem.Framework.ISA.ISADeviceDriverRegistryEntry
		{
			AutoStart = false,
			HasIRQ = false,
			Factory = () => new OnlineDriver()
		});
		manager.AddService(service);
		manager.AddService(new ISADeviceService());

		Assert.Empty(service.GetAllDevices());
		var pending = Assert.Single(service.GetPendingDevices());
		service.Start(pending);
		Assert.Equal(DeviceStatus.Online, pending.Status);
	}

	[Fact]
	public void MultiBytePointerAccessChecksEntireWidth()
	{
		var pointer = new ConstrainedPointer(new Pointer(0x1000), 4);

		Assert.Throws<ArgumentOutOfRangeException>(() => pointer.Read16(3));
		Assert.Throws<ArgumentOutOfRangeException>(() => pointer.Read24(2));
		Assert.Throws<ArgumentOutOfRangeException>(() => pointer.Read32(1));
		Assert.Throws<ArgumentOutOfRangeException>(() => pointer.Read64(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => pointer.Write32(uint.MaxValue, 0));
		pointer.Write32(0, 0x12345678);
		Assert.Equal(0x12345678u, pointer.Read32(0));
	}

	[Fact]
	public void AddressRegionContainsDoesNotOverflow()
	{
		var region = new AddressRegion(new Pointer(ulong.MaxValue - 3), 8);

		Assert.True(region.Contains(new Pointer(ulong.MaxValue)));
		Assert.False(region.Contains(new Pointer(0)));
		Assert.False(region.Contains(new Pointer(ulong.MaxValue - 4)));
	}

	[Fact]
	public void MMIORegistryMatchesSubsystemIDs()
	{
		var entry = new MMIODeviceDriverRegistryEntry { DeviceID = 2, VendorID = 0x1AF4, MatchVendorID = true };
		var configuration = new MMIODeviceConfiguration(0x1000, 0x200, "mmio0", "test");

		Assert.True(entry.IsMatch(configuration, 2, 0x1AF4));
		Assert.False(entry.IsMatch(configuration, 1, 0x1AF4));
		Assert.False(entry.IsMatch(configuration, 2, 0));
		Assert.Equal(DeviceBusType.MMIO, entry.BusType);
	}

	[Fact]
	public void DiskReadFailureIsNotReturnedAsData()
	{
		var controller = new FakeDiskController { ReadResult = false };
		var driver = new DiskDeviceDriver();
		var device = new Device
		{
			Configuration = new DiskDeviceConfiguration { DriveNbr = 0 },
			Parent = new Device { Name = "fake", DeviceDriver = controller }
		};
		driver.Setup(device);
		driver.Initialize();
		driver.Probe();
		driver.Start();

		Assert.Throws<InvalidOperationException>(() => driver.ReadBlock(0, 1));
		Assert.False(driver.ReadBlock(0, 1, new byte[512]));
		Assert.False(driver.ReadBlock(2, 1, new byte[512]));
	}

	private sealed class RecordingHardwareAbstraction : FakeHardwareAbstraction
	{
		public List<(string Severity, string Component, string Event, string Key, string Value)> Records { get; } = new();
		public List<(string Severity, string Component, string Event, string Key1, string Value1, string Key2, ulong Value2)> StatusRecords { get; } = new();
		public List<string> LegacyRecords { get; } = new();

		public override void DebugWrite(string message) => LegacyRecords.Add(message);

		public override void DebugWriteLine(string message) => LegacyRecords.Add(message);

		public override void DebugWriteLineM1(string severity, string component, string eventName, string key, string value)
			=> Records.Add((severity, component, eventName, key, value));

		public override void DebugWriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2)
			=> StatusRecords.Add((severity, component, eventName, key1, value1, key2, value2));
	}

	private sealed class ThrowingDriver : BaseDeviceDriver
	{
		public override void Initialize() => throw new InvalidOperationException("expected");
	}

	private sealed class OnlineDriver : BaseDeviceDriver
	{
		public int InterruptCount { get; private set; }

		public override void Initialize() => Device.Name = "online";

		public override void Probe() => Device.Status = DeviceStatus.Available;

		public override void Start() => Device.Status = DeviceStatus.Online;

		public override bool OnInterrupt()
		{
			InterruptCount++;
			return true;
		}
	}

	private sealed class EventObserver : BaseService
	{
		public List<ServiceEvent> Events { get; } = new List<ServiceEvent>();

		public ServiceEvent LastEvent => Events[Events.Count - 1];

		public override void PostEvent(ServiceEvent serviceEvent) => Events.Add(serviceEvent);
	}

		private sealed class FakeDiskController : BaseDeviceDriver, IDiskControllerDevice
	{
		public bool ReadResult { get; set; } = true;

		public override void Initialize() { }

		public uint MaximumDriveCount => 1;

		public bool Open(uint drive) => drive == 0;

		public bool Release(uint drive) => true;

		public bool ReadBlock(uint drive, ulong block, uint count, byte[] data) => ReadResult;

		public bool WriteBlock(uint drive, ulong block, uint count, byte[] data) => true;

		public uint GetSectorSize(uint drive) => 512;

		public ulong GetTotalSectors(uint drive) => 2;

		public bool CanWrite(uint drive) => true;
	}
}

public class FakeHardwareAbstraction : BaseHardwareAbstraction
{
	public override uint PageSize => 4096;

	public PlatformArchitecture Architecture { get; set; } = PlatformArchitecture.X86;

	public override PlatformArchitecture PlatformArchitecture => Architecture;

	public override ConstrainedPointer GetPhysicalMemory(Pointer address, uint size) => new ConstrainedPointer(address, size);

	public override void DisableInterrupts() { }

	public override void EnableInterrupts() { }

	public override uint SaveAndDisableInterrupts() => 0;

	public override void RestoreInterrupts(uint state) { }

	public override void Sleep(uint milliseconds) { }

	public override void ProcessInterrupt(byte irq) { }

	public override ConstrainedPointer AllocateVirtualMemory(uint size, uint alignment) => throw new NotSupportedException();

	public override ConstrainedPointer AllocateDmaMemory(uint size, uint alignment) => throw new NotSupportedException();

	public override void DebugWrite(string message) { }

	public override void DebugWriteHex(ulong value) { }

	public override void DebugWriteLine(string message) { }

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key, string value) { }

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) { }

	public override void DebugWriteLineM1Hex(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) { }

	public override void Abort(string message) => throw new InvalidOperationException(message);

	public override void Yield() { }

	public override byte In8(ushort address) => 0;

	public override ushort In16(ushort address) => 0;

	public override uint In32(ushort address) => 0;

	public override void Out8(ushort address, byte data) { }

	public override void Out16(ushort address, ushort data) { }

	public override void Out32(ushort address, uint data) { }
}

public sealed class NullMappingHardwareAbstraction : FakeHardwareAbstraction
{
	public override ConstrainedPointer GetPhysicalMemory(Pointer address, uint size) => new ConstrainedPointer(Pointer.Zero, size);
}
