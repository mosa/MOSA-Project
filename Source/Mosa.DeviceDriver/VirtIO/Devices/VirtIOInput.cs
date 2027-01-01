// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>Shared lifecycle for capability-selected VirtIO input devices.</summary>
public abstract class VirtIOInput : BaseDeviceDriver
{
	private readonly Func<Device, VirtIOInputProtocol> protocolFactory;
	private readonly Func<Device, IVirtIOFrameworkRuntime> runtimeFactory;
	private readonly VirtIOInputRole expectedRole;
	private readonly object sync = new object();
	private VirtIOInputProtocol protocol;
	private IVirtIOFrameworkRuntime runtime;
	private bool initialized;
	private bool failed;
	private bool stopRequested;
	private bool disposed;

	private protected VirtIOInput(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess, VirtIOInputRole expectedRole)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (registerAccess == null)
			throw new ArgumentNullException(nameof(registerAccess));
		this.expectedRole = expectedRole;
		runtimeFactory = device => VirtIOFrameworkRuntime.CreateMMIO(device, hal, wait, registerAccess, 18);
	}

	private protected VirtIOInput(IVirtIOFrameworkRuntime runtime, VirtIOInputRole expectedRole)
		: this(_ => new VirtIOInputProtocol(runtime), _ => runtime, expectedRole)
	{
		this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
	}

	internal VirtIOInput(Func<Device, VirtIOInputProtocol> protocolFactory, Func<Device, IVirtIOFrameworkRuntime> runtimeFactory, VirtIOInputRole expectedRole)
	{
		this.protocolFactory = protocolFactory ?? throw new ArgumentNullException(nameof(protocolFactory));
		this.runtimeFactory = runtimeFactory ?? throw new ArgumentNullException(nameof(runtimeFactory));
		this.expectedRole = expectedRole;
	}

	private protected object Sync => sync;

	private protected VirtIOInputProtocol Protocol => protocol;

	private protected bool CanPoll => initialized && !failed && !stopRequested && !disposed && Device.Status == DeviceStatus.Online;

	public override void Initialize()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			if (initialized || protocol != null)
				throw new InvalidOperationException("VirtIO input driver is already initialized");
			try
			{
				runtime ??= runtimeFactory(Device);
				protocol = protocolFactory == null
					? new VirtIOInputProtocol(runtime.Transport, runtime.Wait, runtime.Allocator, runtime.Ordering)
					: protocolFactory(Device) ?? throw new InvalidOperationException("VirtIO input protocol factory returned null");
				protocol.Initialize();
				if (protocol.Role != expectedRole)
					throw new NotSupportedException("VirtIO input capabilities do not match the selected role");
				initialized = true;
				Device.Name = expectedRole == VirtIOInputRole.Keyboard ? "VIRTIO_INPUT_KEYBOARD" : "VIRTIO_INPUT_MOUSE";
			}
			catch
			{
				Fail();
				TryCleanup();
				throw;
			}
		}
	}

	public override void Probe()
	{
		lock (sync)
		{
			if (failed || stopRequested || disposed || Device.Status == DeviceStatus.Error)
				return;
			Device.Status = initialized && protocol.Role == expectedRole ? DeviceStatus.Available : DeviceStatus.NotFound;
		}
	}

	public override void Start()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			if (!initialized)
				throw new InvalidOperationException("VirtIO input driver is not initialized");
			Device.Status = DeviceStatus.Online;
		}
	}

	public override void Stop()
	{
		lock (sync)
		{
			if (disposed)
				return;
			stopRequested = true;
			if (!failed && Device.Status != DeviceStatus.Error)
				Device.Status = DeviceStatus.Offline;
			TryCleanup();
			if (failed || Device.Status == DeviceStatus.Error)
				Device.Status = DeviceStatus.Error;
		}
	}

	private protected bool TryPoll(out VirtIOInputEvent inputEvent)
	{
		lock (sync)
		{
			inputEvent = default;
			if (!CanPoll)
				return false;
			try
			{
				return protocol.TryPoll(out inputEvent);
			}
			catch
			{
				Fail();
				throw;
			}
		}
	}

	private bool TryCleanup()
	{
		var success = true;
		if (protocol != null)
		{
			try
			{
				if (protocol.TryDispose(out _))
					protocol = null;
				else
				{
					success = false;
					Fail();
				}
			}
			catch
			{
				success = false;
				Fail();
			}
		}
		if (runtime != null && protocol == null)
		{
			try
			{
				if (runtime.TryDispose(out _))
					runtime = null;
				else
				{
					success = false;
					Fail();
				}
			}
			catch
			{
				success = false;
				Fail();
			}
		}
		if (success)
		{
			initialized = false;
			disposed = true;
		}
		return success;
	}

	private void ThrowIfUnavailable()
	{
		if (disposed || stopRequested)
			throw new ObjectDisposedException(GetType().Name);
		if (failed || Device.Status == DeviceStatus.Error)
			throw new InvalidOperationException("VirtIO input requires cleanup after a failed operation");
	}

	private void Fail()
	{
		failed = true;
		Device.Status = DeviceStatus.Error;
	}
}
