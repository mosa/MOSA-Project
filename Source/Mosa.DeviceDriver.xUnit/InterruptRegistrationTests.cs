// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class InterruptRegistrationTests
{
	private sealed class Driver : BaseDeviceDriver
	{
		public int Interrupts;

		public override void Initialize() { }

		public override void Probe() => Device.Status = DeviceStatus.Available;

		public override void Start() => Device.Status = DeviceStatus.Online;

		public override bool OnInterrupt()
		{
			Interrupts++;
			return true;
		}
	}

	private sealed class TrackingHal : FakeHardwareAbstraction, IDisposable
	{
		public readonly ManualResetEventSlim DisableEntered = new();
		public readonly ManualResetEventSlim AllowDisable = new();
		public bool BlockDisable;
		public bool Remap;
		public bool RejectConfiguration;
		public bool ConfiguredIsa;
		public bool ConfiguredActiveLow;
		public bool ConfiguredLevel;
		public bool ConfiguredFirst;
		public byte ConfiguredRoute;
		public byte EnabledRoute;
		public byte DisabledRoute;
		public int Enabled;

		public override int ResolveHardwareInterrupt(uint interrupt, bool isa)
		{
			ConfiguredIsa = isa;
			return Remap && (interrupt == 11 || interrupt == 256) ? 50 : base.ResolveHardwareInterrupt(interrupt, isa);
		}

		public override bool ConfigureHardwareInterrupt(byte route, bool activeLow, bool levelTriggered, bool firstHandler)
		{
			ConfiguredRoute = route;
			ConfiguredActiveLow = activeLow;
			ConfiguredLevel = levelTriggered;
			ConfiguredFirst = firstHandler;
			return !RejectConfiguration;
		}

		public override void EnableHardwareInterrupt(byte irq)
		{
			EnabledRoute = irq;
			Volatile.Write(ref Enabled, 1);
		}

		public override void DisableHardwareInterrupt(byte irq)
		{
			DisabledRoute = irq;
			if (BlockDisable)
			{
				DisableEntered.Set();
				if (!AllowDisable.Wait(TimeSpan.FromSeconds(30)))
					throw new TimeoutException("Timed out waiting to disable the interrupt");
			}

			Volatile.Write(ref Enabled, 0);
		}

		public void Dispose()
		{
			DisableEntered.Dispose();
			AllowDisable.Dispose();
		}
	}

	private static Device CreateDevice(Driver driver) => new()
	{
		Status = DeviceStatus.Online,
		DeviceDriver = driver,
		Resources = new HardwareResources(new List<IOPortRegion>(), new List<AddressRegion>(), 11)
	};

	[Fact]
	public void SharedLineStaysEnabledUntilLastHandlerIsRemoved()
	{
		using var hal = new TrackingHal();
		HAL.Set(hal);
		var service = new DeviceService();
		var firstDriver = new Driver();
		var secondDriver = new Driver();
		var first = CreateDevice(firstDriver);
		var second = CreateDevice(secondDriver);

		service.AddInterruptHandler(first);
		service.AddInterruptHandler(second);
		service.ProcessInterrupt(11);
		Assert.Equal(1, firstDriver.Interrupts);
		Assert.Equal(1, secondDriver.Interrupts);
		service.ReleaseInterruptHandler(first);
		Assert.Equal(1, Volatile.Read(ref hal.Enabled));
		service.ProcessInterrupt(11);
		Assert.Equal(1, firstDriver.Interrupts);
		Assert.Equal(2, secondDriver.Interrupts);
		service.ReleaseInterruptHandler(second);
		Assert.Equal(0, Volatile.Read(ref hal.Enabled));
	}

	[Fact]
	public void RegistrationUsesResolvedRouteAndElectricalCharacteristics()
	{
		using var hal = new TrackingHal { Remap = true };
		HAL.Set(hal);
		var service = new DeviceService();
		var driver = new Driver();
		var device = CreateDevice(driver);
		device.BusType = DeviceBusType.ISA;
		device.Resources = new HardwareResources(new List<IOPortRegion>(), new List<AddressRegion>(),
			new InterruptDescriptor(11, InterruptTrigger.Level, InterruptPolarity.ActiveLow));

		service.AddInterruptHandler(device);
		Assert.True(hal.ConfiguredIsa);
		Assert.Equal(50, hal.ConfiguredRoute);
		Assert.Equal(50, hal.EnabledRoute);
		Assert.True(hal.ConfiguredActiveLow);
		Assert.True(hal.ConfiguredLevel);
		Assert.True(hal.ConfiguredFirst);
		service.ProcessInterrupt(11);
		Assert.Equal(0, driver.Interrupts);
		service.ProcessInterrupt(50);
		Assert.Equal(1, driver.Interrupts);
		service.ReleaseInterruptHandler(device);
		Assert.Equal(50, hal.DisabledRoute);
	}

	[Fact]
	public void FullWidthGsiUsesPlatformRouteWithoutTruncation()
	{
		using var hal = new TrackingHal { Remap = true };
		HAL.Set(hal);
		var service = new DeviceService();
		var manager = new ServiceManager();
		manager.AddService(service);
		var driver = new Driver();
		var resources = new HardwareResources(new List<IOPortRegion>(), new List<AddressRegion>(), new InterruptDescriptor(256));
		var device = service.Initialize(driver, null, resources: resources);

		Assert.Equal(DeviceStatus.Online, device.Status);
		Assert.False(resources.CanRouteInterrupt);
		Assert.Throws<InvalidOperationException>(() => resources.IRQ);
		Assert.Equal(50, hal.EnabledRoute);
		service.ProcessInterrupt(0);
		Assert.Equal(0, driver.Interrupts);
		service.ProcessInterrupt(50);
		Assert.Equal(1, driver.Interrupts);
		service.ReleaseInterruptHandler(device);
		Assert.Equal(50, hal.DisabledRoute);
	}

	[Fact]
	public void IncompatibleSharedRegistrationDoesNotDisturbExistingHandler()
	{
		using var hal = new TrackingHal();
		HAL.Set(hal);
		var service = new DeviceService();
		var firstDriver = new Driver();
		var first = CreateDevice(firstDriver);
		var secondDriver = new Driver();
		var second = CreateDevice(secondDriver);

		service.AddInterruptHandler(first);
		Assert.True(hal.ConfiguredFirst);
		hal.RejectConfiguration = true;
		Assert.Throws<InvalidOperationException>(() => service.AddInterruptHandler(second));
		Assert.False(hal.ConfiguredFirst);
		Assert.Equal(1, Volatile.Read(ref hal.Enabled));
		service.ProcessInterrupt(11);
		Assert.Equal(1, firstDriver.Interrupts);
		Assert.Equal(0, secondDriver.Interrupts);
	}

	[Fact]
	public async Task RegistrationCannotRaceLastRemovalAndLeaveSharedLineMasked()
	{
		using var hal = new TrackingHal();
		HAL.Set(hal);
		var service = new DeviceService();
		var first = CreateDevice(new Driver());
		var secondDriver = new Driver();
		var second = CreateDevice(secondDriver);
		using var attempted = new ManualResetEventSlim();
		service.AddInterruptHandler(first);
		hal.BlockDisable = true;

		var removal = Task.Factory.StartNew(() => service.ReleaseInterruptHandler(first), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		Task registration = null;
		try
		{
			Assert.True(hal.DisableEntered.Wait(TimeSpan.FromSeconds(10)));
			registration = Task.Factory.StartNew(() => { attempted.Set(); service.AddInterruptHandler(second); }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			Assert.True(attempted.Wait(TimeSpan.FromSeconds(10)));
			await Task.Delay(100);
			Assert.False(registration.IsCompleted);
		}
		finally
		{
			hal.AllowDisable.Set();
		}

		await Task.WhenAll(removal, registration).WaitAsync(TimeSpan.FromSeconds(10));
		Assert.Equal(1, Volatile.Read(ref hal.Enabled));
		service.ProcessInterrupt(11);
		Assert.Equal(1, secondDriver.Interrupts);
	}
}
