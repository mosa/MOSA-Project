// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Framework.Generic;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceSystem.Services;

/// <summary>
/// Initializes device drivers and allows retrieving them and processing their interrupts.
/// </summary>
public sealed class DeviceService : BaseService
{
	public const ushort MaxInterrupts = 213;

	/// <summary>
	/// The registered device drivers
	/// </summary>
	private readonly List<DeviceDriverRegistryEntry> registry;

	private readonly List<Device> devices;
	private readonly List<Device> pendingDevices = new List<Device>();

	private readonly InterruptDispatch irqDispatch = new(MaxInterrupts);
	private readonly object sync = new object();
	private readonly object interruptRegistrationSync = new object();

	public DeviceService()
	{
		registry = new List<DeviceDriverRegistryEntry>();
		devices = new List<Device>();
	}

	#region Device Driver Registry

	public void RegisterDeviceDriver(List<DeviceDriverRegistryEntry> deviceDrivers)
	{
		var platformArchitecture = HAL.PlatformArchitecture;

		foreach (var deviceDriver in deviceDrivers)
			if ((deviceDriver.Platform & platformArchitecture) == platformArchitecture)
				RegisterDeviceDriver(deviceDriver);
	}

	public void RegisterDeviceDriver(DeviceDriverRegistryEntry deviceDriver)
	{
		lock (sync)
			registry.Add(deviceDriver);
	}

	public List<DeviceDriverRegistryEntry> GetDeviceDrivers(DeviceBusType busType)
	{
		var drivers = new List<DeviceDriverRegistryEntry>();

		lock (sync)
			foreach (var deviceDriver in registry)
				if (deviceDriver.BusType == busType)
					drivers.Add(deviceDriver);

		return drivers;
	}

	#endregion Device Driver Registry

	#region Initialize Devices Drivers

	protected override void Initialize()
	{
		var drivers = GetDeviceDrivers(DeviceBusType.None);
		foreach (var driver in drivers)
		{
			var entry = (GenericDeviceDriverRegistryEntry)driver;

			HAL.DebugWriteLineM1("I", "device", "generic.registered", "name", entry.Name);

			var ioPortRegions = new List<IOPortRegion>();
			var memoryRegions = new List<AddressRegion>();
			var hardwareResources = entry.HasIRQ
				? new HardwareResources(ioPortRegions, memoryRegions, entry.IRQ)
				: new HardwareResources(ioPortRegions, memoryRegions, (InterruptDescriptor?)null);

			Initialize(entry, null, entry.AutoStart, null, hardwareResources);
		}
	}

	public Device Initialize(DeviceDriverRegistryEntry deviceDriverRegistryEntry, Device parent, bool autoStart = true, BaseDeviceConfiguration configuration = null, HardwareResources resources = null, DeviceBusType fallbackBusType = DeviceBusType.None)
	{
		BaseDeviceDriver deviceDriver = null;
		try
		{
			deviceDriver = deviceDriverRegistryEntry?.Factory();
		}
		catch (Exception exception)
		{
			HAL.DebugWriteLine("Device driver factory failure: " + exception.Message);
			return Initialize(deviceDriver, parent, autoStart, configuration, resources, deviceDriverRegistryEntry, fallbackBusType, exception);
		}

		return Initialize(deviceDriver, parent, autoStart, configuration, resources, deviceDriverRegistryEntry, fallbackBusType);
	}

	public Device Initialize(MMIODeviceDriverRegistryEntry deviceDriverRegistryEntry, Device parent, bool autoStart, MMIODeviceConfiguration configuration, HardwareResources resources)
	{
		BaseDeviceDriver deviceDriver = null;
		try
		{
			deviceDriver = deviceDriverRegistryEntry?.CreateDevice(configuration);
		}
		catch (Exception exception)
		{
			HAL.DebugWriteLine("Device driver factory failure: " + exception.Message);
			return Initialize(deviceDriver, parent, autoStart, configuration, resources, deviceDriverRegistryEntry, DeviceBusType.MMIO, exception);
		}
		return Initialize(deviceDriver, parent, autoStart, configuration, resources, deviceDriverRegistryEntry, DeviceBusType.MMIO);
	}

	public Device Initialize(BaseDeviceDriver deviceDriver, Device parent, bool autoStart = true, BaseDeviceConfiguration configuration = null, HardwareResources resources = null, DeviceDriverRegistryEntry deviceDriverRegistryEntry = null, DeviceBusType fallbackBusType = DeviceBusType.None)
		=> Initialize(deviceDriver, parent, autoStart, configuration, resources, deviceDriverRegistryEntry, fallbackBusType, null);

	private Device Initialize(BaseDeviceDriver deviceDriver, Device parent, bool autoStart, BaseDeviceConfiguration configuration, HardwareResources resources, DeviceDriverRegistryEntry deviceDriverRegistryEntry, DeviceBusType fallbackBusType, Exception factoryException)
	{
		var device = new Device
		{
			BusType = deviceDriverRegistryEntry?.BusType ?? fallbackBusType,
			DeviceDriver = deviceDriver,
			DeviceDriverRegistryEntry = deviceDriverRegistryEntry,
			Parent = parent,
			Configuration = configuration,
			Resources = resources,
			DeviceService = this,
			Status = factoryException == null ? DeviceStatus.Initializing : DeviceStatus.Error
		};

		if (factoryException != null)
		{
			lock (sync)
				devices.Add(device);
			ServiceManager.AddEvent(new ServiceEvent(ServiceEventType.Error, device));
			return device;
		}

		if (autoStart)
			StartDevice(device);
		else
			lock (sync)
				pendingDevices.Add(device);

		return device;
	}

	/// <summary>
	/// Starts a device previously created with autoStart false.
	/// </summary>
	public void Start(Device device)
	{
		if (device == null)
			throw new ArgumentNullException(nameof(device));
		if (!ReferenceEquals(device.DeviceService, this))
			throw new ArgumentException("Device belongs to a different service", nameof(device));

		lock (sync)
		{
			if (!pendingDevices.Remove(device))
				throw new InvalidOperationException("Device has already been started or was not deferred");
		}

		StartDevice(device);
	}

	/// <summary>
	/// Adds the specified device.
	/// </summary>
	/// <param name="device">The device.</param>
	private void StartDevice(Device device)
	{
		lock (sync)
		{
			devices.Add(device);
			device.Parent?.Children.Add(device);
		}

		try
		{
			if (device.DeviceDriver == null)
			{
				device.Status = DeviceStatus.NotFound;
			}
			else if (device.Resources != null && device.Resources.HasInterrupt && ResolveInterruptRoute(device) < 0)
			{
				device.Status = DeviceStatus.Error;
				HAL.DebugWriteLineM1("E", "device", "interrupt.unroutable", "name", device.Name);
			}
			else
			{
				device.Status = DeviceStatus.Initializing;
				device.DeviceDriver.Setup(device);

				if (device.Status == DeviceStatus.Initializing)
				{
					device.DeviceDriver.Initialize();

					HAL.DebugWriteLineM1("D", "device", "driver.initialized", "name", device.Name);

					if (device.Status == DeviceStatus.Initializing)
					{
						device.DeviceDriver.Probe();

						if (device.Status == DeviceStatus.Available)
							device.DeviceDriver.Start();
					}
				}
			}

			if (device.Status == DeviceStatus.Online)
				RegisterInterruptHandler(device, true);
		}
		catch (Exception exception)
		{
			device.Status = DeviceStatus.Error;
			HAL.DebugWriteLineM1("E", "device", "driver.failed", "message", exception.Message);
		}

		if (device.Status == DeviceStatus.Online)
		{
			ServiceManager.AddEvent(new ServiceEvent(ServiceEventType.Start, device));
		}
		else if (device.Status == DeviceStatus.Error)
			ServiceManager.AddEvent(new ServiceEvent(ServiceEventType.Error, device));

		HAL.DebugWriteLineM1("D", "device", "start.complete", "name", device.Name, "status", (ulong)device.Status);
	}

	#endregion Initialize Devices Drivers

	#region Get Devices

	public Device GetFirstDevice<T>()
	{
		lock (sync)
			foreach (var device in devices)
				if (device.DeviceDriver is T)
					return device;

		return null;
	}

	public List<Device> GetDevices<T>()
	{
		var list = new List<Device>();

		lock (sync)
			foreach (var device in devices)
				if (device.DeviceDriver is T)
					list.Add(device);

		return list;
	}

	public Device GetFirstDevice<T>(DeviceStatus status)
	{
		lock (sync)
			foreach (var device in devices)
				if (device.Status == status && device.DeviceDriver is T)
					return device;

		return null;
	}

	public List<Device> GetDevices<T>(DeviceStatus status)
	{
		var list = new List<Device>();

		lock (sync)
			foreach (var device in devices)
				if (device.Status == status && device.DeviceDriver is T)
					list.Add(device);

		return list;
	}

	public List<Device> GetDevices(string name)
	{
		var list = new List<Device>();

		lock (sync)
			foreach (var device in devices)
				if (device.Name == name)
					list.Add(device);

		return list;
	}

	public List<Device> GetChildrenOf(Device parent)
	{
		var list = new List<Device>();

		lock (sync)
			foreach (var device in parent.Children)
				list.Add(device);

		return list;
	}

	public List<Device> GetAllDevices()
	{
		lock (sync)
		{
			var list = new List<Device>(devices.Count);

			foreach (var device in devices)
				list.Add(device);

			return list;
		}
	}

	public List<Device> GetPendingDevices()
	{
		lock (sync)
			return new List<Device>(pendingDevices);
	}

	public List<Device> GetAllDevices(DeviceBusType busType)
	{
		lock (sync)
		{
			var list = new List<Device>(devices.Count);

			foreach (var device in devices)
				if (device.BusType == busType)
					list.Add(device);

			return list;
		}
	}

	public bool CheckExists(Device parent, ulong componentID)
	{
		lock (sync)
			foreach (var device in devices)
				if (device.Parent == parent && device.ComponentID == componentID)
					return true;

		return false;
	}

	#endregion Get Devices

	#region Interrupts

	public void ProcessInterrupt(byte irq)
	{
		if (irq < MaxInterrupts)
			irqDispatch.Process(irq);
	}

	[Mosa.Runtime.NoSafePoint]
	public bool ProcessInterruptTopHalf(byte irq) => irqDispatch.ProcessTopHalf(irq);

	public void ProcessDeferredInterrupt(byte irq) => irqDispatch.ProcessDeferred(irq);

	public void AddInterruptHandler(Device device)
	{
		HAL.DebugWriteLine("DeviceService::AddInterruptHandler()");
		RegisterInterruptHandler(device, false);
		HAL.DebugWriteLine("DeviceService::AddInterruptHandler() [Exit]");
	}

	private int ResolveInterruptRoute(Device device)
	{
		var interrupt = device.Resources.Interrupt.Value;
		var route = HAL.ResolveHardwareInterrupt(interrupt.GlobalSystemInterrupt, device.BusType == DeviceBusType.ISA);
		return route >= 0 && route < MaxInterrupts ? route : -1;
	}

	private void RegisterInterruptHandler(Device device, bool notifyStarted)
	{
		if (device?.Status != DeviceStatus.Online || device.Resources == null || !device.Resources.HasInterrupt)
			return;

		var route = ResolveInterruptRoute(device);
		if (route < 0)
			throw new InvalidOperationException("Device interrupt has no valid platform route");

		var irq = (byte)route;
		var interrupt = device.Resources.Interrupt.Value;
		lock (interruptRegistrationSync)
		{
			if (!HAL.ConfigureHardwareInterrupt(irq, interrupt.Polarity == InterruptPolarity.ActiveLow,
				interrupt.Trigger == InterruptTrigger.Level, !irqDispatch.HasHandlers(irq)))
				throw new InvalidOperationException("Device interrupt configuration is incompatible or unavailable");

			if (notifyStarted)
				irqDispatch.AddStarted(irq, device);
			else
				irqDispatch.Add(irq, device);

			if (device.Status == DeviceStatus.Online)
				HAL.EnableHardwareInterrupt(irq);
		}
	}

	public void ReleaseInterruptHandler(Device device)
	{
		if (device.Resources == null || !device.Resources.HasInterrupt)
			return;

		var route = ResolveInterruptRoute(device);
		if (route < 0)
			throw new InvalidOperationException("Device interrupt has no valid platform route");

		var irq = (byte)route;
		lock (interruptRegistrationSync)
		{
			irqDispatch.Remove(irq, device);
			if (!irqDispatch.HasHandlers(irq))
				HAL.DisableHardwareInterrupt(irq);
		}
	}

	#endregion Interrupts
}
