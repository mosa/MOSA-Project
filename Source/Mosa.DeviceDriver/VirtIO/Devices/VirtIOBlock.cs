// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>Framework adapter for a strictly read-only transport-neutral VirtIO disk.</summary>
public sealed class VirtIOBlock : BaseDeviceDriver, IDiskControllerDevice
{
	private readonly Func<Device, VirtIOBlockProtocol> protocolFactory;
	private readonly Func<Device, IVirtIOFrameworkRuntime> runtimeFactory;
	private readonly object sync = new object();
	private VirtIOBlockProtocol protocol;
	private IVirtIOFrameworkRuntime runtime;
	private bool initialized;
	private bool failed;
	private bool stopRequested;
	private bool disposed;

	public VirtIOBlock(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (registerAccess == null)
			throw new ArgumentNullException(nameof(registerAccess));
		runtimeFactory = device => VirtIOFrameworkRuntime.CreateMMIO(device, hal, wait, registerAccess, 2);
		protocolFactory = _ => new VirtIOBlockProtocol(runtime.Transport, runtime.Wait, runtime.Allocator, runtime.Ordering);
	}

	internal VirtIOBlock(Func<Device, VirtIOBlockProtocol> protocolFactory, Func<Device, IVirtIOFrameworkRuntime> runtimeFactory)
	{
		this.protocolFactory = protocolFactory ?? throw new ArgumentNullException(nameof(protocolFactory));
		this.runtimeFactory = runtimeFactory ?? throw new ArgumentNullException(nameof(runtimeFactory));
	}

	public uint MaximumDriveCount => 1;

	public override void Initialize()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			if (initialized || protocol != null || runtime != null)
				throw new InvalidOperationException("VirtIO block driver is already initialized");
			Device.Name = "VIRTIO_BLOCK";
			try
			{
				runtime = runtimeFactory(Device);
				protocol = protocolFactory(Device) ?? throw new InvalidOperationException("VirtIO block protocol factory returned null");
				protocol.Initialize();
				initialized = true;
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
			Device.Status = initialized && protocol.SectorCount != 0 ? DeviceStatus.Available : DeviceStatus.NotFound;
		}
	}

	public override void Start()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			if (!initialized || protocol.SectorCount == 0)
				throw new InvalidOperationException("VirtIO block device has no readable capacity");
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

	public bool Open(uint drive) => drive == 0 && CanUseDevice();

	public bool Release(uint drive) => drive == 0;

	public uint GetSectorSize(uint drive) => drive == 0 && CanUseDevice() ? VirtIOBlockProtocol.SectorSize : 0;

	public ulong GetTotalSectors(uint drive) => drive == 0 && CanUseDevice() ? protocol.SectorCount : 0;

	public bool CanWrite(uint drive) => false;

	public bool ReadBlock(uint drive, ulong block, uint count, byte[] data)
	{
		if (data == null)
			return false;
		lock (sync)
		{
			if (!CanUseDevice() || drive != 0)
				return false;
			try
			{
				return protocol.ReadBlock(block, count, data);
			}
			catch
			{
				Fail();
				throw;
			}
		}
	}

	public bool WriteBlock(uint drive, ulong block, uint count, byte[] data) => false;

	private bool CanUseDevice() => initialized && !failed && !stopRequested && !disposed && Device.Status == DeviceStatus.Online;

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
			throw new ObjectDisposedException(nameof(VirtIOBlock));
		if (failed || Device.Status == DeviceStatus.Error)
			throw new InvalidOperationException("VirtIO block requires cleanup after a failed operation");
	}

	private void Fail()
	{
		failed = true;
		Device.Status = DeviceStatus.Error;
	}
}
