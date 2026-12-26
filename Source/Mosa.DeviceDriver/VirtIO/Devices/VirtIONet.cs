// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Network;
using Mosa.DeviceDriver.VirtIO.PCI;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Framework network driver for the replacement synchronous VirtIO protocol.
/// </summary>
public sealed class VirtIONet : BaseDeviceDriver, INetworkDevice
{
	private readonly Func<Device, IVirtIONetDeviceProtocol> protocolFactory;
	private readonly Func<Device, IVirtIOFrameworkRuntime> runtimeFactory;
	private readonly object sync = new object();
	private IVirtIONetDeviceProtocol protocol;
	private IVirtIOFrameworkRuntime runtime;
	private bool initialized;
	private bool failed;
	private bool stopRequested;
	private bool disposed;
	private readonly NetworkDeviceCounters counters = new NetworkDeviceCounters();

	public VirtIONet()
	{
		runtimeFactory = _ => throw new NotSupportedException("VirtIO network requires explicit platform services; no legacy fallback is permitted");
		protocolFactory = _ => throw new NotSupportedException("VirtIO network requires explicit platform services; no legacy fallback is permitted");
	}

	public VirtIONet(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIOPciRegionMapper mapper)
		: this(hal, wait, mapper, false)
	{ }

	public VirtIONet(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, bool useAlternatePciConfiguration)
		: this(hal, wait, null, useAlternatePciConfiguration)
	{ }

	public VirtIONet(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (registerAccess == null)
			throw new ArgumentNullException(nameof(registerAccess));
		runtimeFactory = device => VirtIOFrameworkRuntime.CreateMMIO(device, hal, wait, registerAccess, 1);
		protocolFactory = device => new VirtIONetProtocol(runtime.Transport, runtime.Wait, runtime.Allocator, runtime.Ordering);
	}

	private VirtIONet(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIOPciRegionMapper mapper, bool useAlternatePciConfiguration)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (!useAlternatePciConfiguration && mapper == null)
			throw new ArgumentNullException(nameof(mapper));
		runtimeFactory = device => useAlternatePciConfiguration
			? VirtIOFrameworkRuntime.CreateAlternate(device, hal, wait, 1)
			: VirtIOFrameworkRuntime.Create(device, hal, wait, mapper, 1);
		protocolFactory = device => new VirtIONetProtocol(runtime.Transport, runtime.Wait, runtime.Allocator, runtime.Ordering);
	}

	internal VirtIONet(Func<Device, IVirtIONetDeviceProtocol> protocolFactory, Func<Device, IVirtIOFrameworkRuntime> runtimeFactory)
	{
		this.protocolFactory = protocolFactory ?? throw new ArgumentNullException(nameof(protocolFactory));
		this.runtimeFactory = runtimeFactory ?? throw new ArgumentNullException(nameof(runtimeFactory));
	}

	public byte[] MACAddress
	{
		get
		{
			lock (sync)
				return initialized && !failed && !disposed && !stopRequested ? protocol.MACAddress : null;
		}
	}

	public NetworkDeviceStatistics GetStatistics() => counters.GetSnapshot();

	public override void Initialize()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			if (initialized)
				throw new InvalidOperationException("VirtIO network driver is already initialized");
			if (protocol != null || runtime != null)
				throw new InvalidOperationException("VirtIO network cleanup must complete before initialization can be retried");
			Device.Name = "VIRTIO_NET";
			try
			{
				runtime = runtimeFactory(Device);
				protocol = protocolFactory(Device) ?? throw new InvalidOperationException("VirtIO network protocol factory returned null");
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
			Device.Status = initialized && protocol.MACAddress != null ? DeviceStatus.Available : DeviceStatus.NotFound;
		}
	}

	public override void Start()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			if (!initialized)
				throw new InvalidOperationException("VirtIO network driver is not initialized");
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

	public bool SendPacket(byte[] packet) => SendPacket(packet, 0, packet == null ? 0u : (uint)packet.Length);

	public bool SendPacket(byte[] packet, uint offset, uint length)
	{
		if (packet == null)
		{
			counters.RecordTransmitRejected();
			return false;
		}
		lock (sync)
		{
			if (!CanUseDevice())
			{
				counters.RecordTransmitRejected();
				return false;
			}
			try
			{
				var success = protocol.SendPacket(packet, offset, length);
				if (success)
					counters.RecordTransmit(length);
				else
					counters.RecordTransmitRejected();
				return success;
			}
			catch
			{
				counters.RecordTransmitRejected();
				Fail();
				throw;
			}
		}
	}

	public int ReceivePacket(byte[] packet)
	{
		if (packet == null)
		{
			counters.RecordReceiveError();
			return -1;
		}
		lock (sync)
		{
			if (!CanUseDevice())
			{
				counters.RecordReceiveError();
				return -1;
			}
			try
			{
				var result = protocol.ReceivePacket(packet);
				if (result > 0)
					counters.RecordReceive((uint)result);
				else if (result < 0)
					counters.RecordReceiveError();
				return result;
			}
			catch
			{
				counters.RecordReceiveError();
				Fail();
				throw;
			}
		}
	}

	private bool CanUseDevice() => initialized && !failed && !stopRequested && !disposed && Device.Status == DeviceStatus.Online;

	private bool TryCleanup()
	{
		var success = true;
		string error = null;
		if (protocol != null)
		{
			try
			{
				if (!protocol.TryDispose(out var protocolError))
				{
					success = false;
					error = protocolError;
					Fail();
				}
				else
					protocol = null;
			}
			catch (Exception exception)
			{
				success = false;
				error = exception.Message;
				Fail();
			}
		}
		if (runtime != null && protocol == null)
		{
			try
			{
				if (!runtime.TryDispose(out var runtimeError))
				{
					success = false;
					error = error == null ? runtimeError : error + "; " + runtimeError;
					Fail();
				}
				else
					runtime = null;
			}
			catch (Exception exception)
			{
				success = false;
				error = error == null ? exception.Message : error + "; " + exception.Message;
				Fail();
			}
		}
		if (success)
		{
			initialized = false;
			disposed = true;
			return true;
		}
		TryLogCleanupError("VirtIO network cleanup failed: " + error);
		return false;
	}

	private static void TryLogCleanupError(string error)
	{
		if (string.IsNullOrEmpty(error))
			return;
		try
		{
			HAL.DebugWriteLine(error);
		}
		catch
		{
			// Logging must not replace the original initialization or cleanup error.
		}
	}

	private void ThrowIfUnavailable()
	{
		if (disposed || stopRequested)
			throw new ObjectDisposedException(nameof(VirtIONet));
		if (failed || Device.Status == DeviceStatus.Error)
			throw new InvalidOperationException("VirtIO network requires cleanup after a failed operation");
	}

	private void Fail()
	{
		failed = true;
		Device.Status = DeviceStatus.Error;
	}
}
