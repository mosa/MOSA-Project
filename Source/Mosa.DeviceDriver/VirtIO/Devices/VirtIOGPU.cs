// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.DeviceDriver.VirtIO.PCI;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Graphics;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Framebuffer-only framework driver for the replacement VirtIO GPU protocol.
/// </summary>
public sealed class VirtIOGPU : BaseDeviceDriver, IGraphicsDevice, IResizableGraphicsDevice
{
	private const uint BytesPerPixel = 4;
	private readonly Func<Device, IVirtIOGPUDeviceProtocol> protocolFactory;
	private readonly Func<Device, IVirtIOFrameworkRuntime> runtimeFactory;
	private readonly object sync = new object();
	private IVirtIOGPUDeviceProtocol protocol;
	private IVirtIOFrameworkRuntime runtime;
	private Generation generation;
	private bool published;
	private bool initialized;
	private bool failed;
	private bool stopRequested;
	private bool disposed;
	private uint rejectedWidth;
	private uint rejectedHeight;
	private bool hasRejectedSize;

	public Action<string> StatusMessage { get; set; }

	public VirtIOGPU()
	{
		runtimeFactory = _ => throw new NotSupportedException("VirtIO GPU requires explicit platform services; no legacy fallback is permitted");
		protocolFactory = _ => throw new NotSupportedException("VirtIO GPU requires explicit platform services; no legacy fallback is permitted");
	}

	public VirtIOGPU(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIOPciRegionMapper mapper)
		: this(hal, wait, mapper, false)
	{ }

	public VirtIOGPU(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, bool useAlternatePciConfiguration)
		: this(hal, wait, null, useAlternatePciConfiguration)
	{ }

	private VirtIOGPU(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIOPciRegionMapper mapper, bool useAlternatePciConfiguration)
	{
		if (hal == null)
			throw new ArgumentNullException(nameof(hal));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (!useAlternatePciConfiguration && mapper == null)
			throw new ArgumentNullException(nameof(mapper));
		runtimeFactory = device => useAlternatePciConfiguration
			? VirtIOFrameworkRuntime.CreateAlternate(device, hal, wait, 16)
			: VirtIOFrameworkRuntime.Create(device, hal, wait, mapper, 16);
		protocolFactory = device => new VirtIOGPUProtocol(runtime.Transport, runtime.Wait, runtime.Allocator, runtime.Ordering);
	}

	internal VirtIOGPU(Func<Device, IVirtIOGPUDeviceProtocol> protocolFactory, Func<Device, IVirtIOFrameworkRuntime> runtimeFactory)
	{
		this.protocolFactory = protocolFactory ?? throw new ArgumentNullException(nameof(protocolFactory));
		this.runtimeFactory = runtimeFactory ?? throw new ArgumentNullException(nameof(runtimeFactory));
	}

	public FrameBuffer32 FrameBuffer
	{
		get
		{
			lock (sync)
				return published && !failed && !stopRequested && !disposed && Device.Status != DeviceStatus.Error ? generation?.View : null;
		}
	}

	public override void Initialize()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			EnsureRevocableFrameBufferSupported();
			if (initialized)
				throw new InvalidOperationException("VirtIO GPU driver is already initialized");
			if (protocol != null || runtime != null || generation != null)
				throw new InvalidOperationException("VirtIO GPU cleanup must complete before initialization can be retried");
			Device.Name = "VIRTIO_GPU";
			try
			{
				runtime = runtimeFactory(Device);
				protocol = protocolFactory(Device) ?? throw new InvalidOperationException("VirtIO GPU protocol factory returned null");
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
			Device.Status = initialized ? DeviceStatus.Available : DeviceStatus.NotFound;
		}
	}

	public override void Start()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			if (!initialized)
				throw new InvalidOperationException("VirtIO GPU driver is not initialized");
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
			published = false;
			if (!failed && Device.Status != DeviceStatus.Error)
				Device.Status = DeviceStatus.Offline;
			TryCleanup();
			if (failed || Device.Status == DeviceStatus.Error)
				Device.Status = DeviceStatus.Error;
		}
	}

	public bool TryResize()
	{
		lock (sync)
		{
			EnsureOnline();
			uint width, height;
			try
			{
				if (!protocol.TryGetDisplaySize(out width, out height))
					return false;
			}
			catch
			{
				Fail();
				throw;
			}
			if (width < 320 || height < 240 || width > 4096 || height > 4096 || (ulong)width * height > 4096 * 2160)
			{
				if (!hasRejectedSize || width != rejectedWidth || height != rejectedHeight)
				{
					var message = "VirtIO GPU: unsupported display size " + width + "x" + height;
					HAL.DebugWriteLine(message);
					StatusMessage?.Invoke("Warning: " + message);
				}
				rejectedWidth = width;
				rejectedHeight = height;
				hasRejectedSize = true;
				return false;
			}
			hasRejectedSize = false;
			if (generation?.View != null && generation.View.Width == width && generation.View.Height == height)
				return false;

			SetMode(width, height);
			return true;
		}
	}

	public void SetMode(uint width, uint height)
	{
		lock (sync)
		{
			EnsureOnline();
			var size = CheckedSize(width, height);
			if (generation != null && !generation.Lifetime.TryRetireIdle())
				throw new InvalidOperationException("VirtIO GPU framebuffer is still in use; mode change must be retried");

			published = false;
			try
			{
				if (generation != null)
				{
					// The protocol has one resource ID. Only confirmed completion of
					// both detach and unref permits pre-reset backing release.
					protocol.DisableScanout();
					protocol.DestroyResource();
					if (!protocol.IsResourceDestroyed)
						throw new InvalidOperationException("VirtIO GPU resource teardown was not confirmed; backing remains owned");
					DisposeBacking(generation);
					if (generation.Backing != null)
						throw new InvalidOperationException("VirtIO GPU backing release did not complete");
					generation = null;
				}

				// Install the owner before allocation so every failure retains it.
				var candidate = new Generation();
				generation = candidate;
				try
				{
					candidate.Backing = runtime.AllocateFrameBuffer(size, 4096);
				}
				catch (VirtIOHalMemoryAllocationException exception)
				{
					candidate.Backing = exception.Memory;
					throw;
				}

				if (!(candidate.Backing is IVirtIOFrameBufferMemory cpuMemory))
					throw new NotSupportedException("VirtIO GPU framebuffer requires a bounded CPU mapping distinct from its device address");
				var cpu = cpuMemory.Cpu;
				if (cpu.Address.IsNull || cpu.Size < size)
					throw new InvalidOperationException("VirtIO GPU framebuffer CPU mapping is invalid");
				candidate.Backing.Clear();
				runtime.Ordering.Synchronize(candidate.Backing, VirtIODmaDirection.ToDevice);
				protocol.CreateResource(width, height, candidate.Backing.DeviceAddress, size);
				candidate.View = new FrameBuffer32(new ConstrainedPointer(cpu.Address, size), width, height, (x, y) => (y * width + x) * BytesPerPixel, candidate.Lifetime.Acquire);
				candidate.Lifetime.Activate();
				published = true;
			}
			catch
			{
				generation?.Lifetime.Retire();
				Fail();
				throw;
			}
		}
	}

	public void Disable() => throw new NotSupportedException("VirtIO GPU suspend/resume is not implemented; use Stop for terminal cleanup");

	public void Enable() => throw new NotSupportedException("VirtIO GPU suspend/resume is not implemented; use Start during framework initialization");

	public void Update(uint x, uint y, uint width, uint height)
	{
		lock (sync)
		{
			EnsureOnline();
			var current = generation ?? throw new InvalidOperationException("VirtIO GPU mode has not been set");
			var view = current.View;
			if (view == null || x >= view.Width || y >= view.Height || width == 0 || height == 0)
				return;
			width = Math.Min(width, view.Width - x);
			height = Math.Min(height, view.Height - y);
			if (width == 0 || height == 0)
				return;
			var lease = current.Lifetime.Acquire();
			try
			{
				runtime.Ordering.Synchronize(current.Backing, VirtIODmaDirection.ToDevice);
				protocol.Update(x, y, width, height, view.Width, view.Height);
			}
			catch
			{
				Fail();
				throw;
			}
			finally
			{
				lease.Dispose();
			}
		}
	}

	public void CopyRectangle(uint x, uint y, uint newX, uint newY, uint width, uint height)
	{
		lock (sync)
		{
			EnsureOnline();
			var current = generation;
			var view = current?.View;
			if (view == null || x >= view.Width || y >= view.Height || newX >= view.Width || newY >= view.Height)
				return;
			width = Math.Min(width, Math.Min(view.Width - x, view.Width - newX));
			height = Math.Min(height, Math.Min(view.Height - y, view.Height - newY));
			if (width == 0 || height == 0)
				return;

			var lease = current.Lifetime.Acquire();
			try
			{
				var copyRowsBackward = newY > y && newY < y + height;
				var firstRow = copyRowsBackward ? (int)height - 1 : 0;
				var rowEnd = copyRowsBackward ? -1 : (int)height;
				var rowStep = copyRowsBackward ? -1 : 1;
				for (var row = firstRow; row != rowEnd; row += rowStep)
				{
					if (newY == y && newX > x && newX < x + width)
					{
						for (var column = (int)width - 1; column >= 0; column--)
							view.SetPixel(view.GetPixel(x + (uint)column, y + (uint)row), newX + (uint)column, newY + (uint)row);
					}
					else
					{
						for (var column = 0u; column < width; column++)
							view.SetPixel(view.GetPixel(x + column, y + (uint)row), newX + column, newY + (uint)row);
					}
				}
				runtime.Ordering.Synchronize(current.Backing, VirtIODmaDirection.ToDevice);
				protocol.Update(newX, newY, width, height, view.Width, view.Height);
			}
			catch
			{
				Fail();
				throw;
			}
			finally
			{
				lease.Dispose();
			}
		}
	}

	public bool SupportsHardwareCursor() => false;

	public void DefineCursor(FrameBuffer32 image) => throw new NotSupportedException("VirtIO GPU hardware cursors are not supported by this driver");

	public void SetCursor(bool visible, uint x, uint y) => throw new NotSupportedException("VirtIO GPU hardware cursors are not supported by this driver");

	private bool TryCleanup()
	{
		var pending = false;
		var cleanupFailed = false;
		string error = null;
		if (generation != null && !generation.Lifetime.Retire())
		{
			pending = true;
			error = "VirtIO GPU framebuffer users are still active; cleanup must be retried";
		}

		// Reset is mandatory even when users are busy or the device already failed.
		if (protocol != null)
		{
			try
			{
				if (!protocol.TryDispose(out var protocolError))
				{
					pending = true;
					cleanupFailed = true;
					error = error == null ? protocolError : error + "; " + protocolError;
				}
				else
					protocol = null;
			}
			catch (Exception exception)
			{
				pending = true;
				cleanupFailed = true;
				error = error == null ? exception.Message : error + "; " + exception.Message;
			}
		}

		// Protocol cleanup returning true is the conservative proof that reset and
		// protocol-owned DMA cleanup completed. Only then may backing be released.
		if (generation != null && protocol == null && generation.Lifetime.Retire())
			DisposeBacking(generation);

		if (generation?.Backing == null && protocol == null && runtime != null)
		{
			try
			{
				if (!runtime.TryDispose(out var runtimeError))
				{
					pending = true;
					cleanupFailed = true;
					error = error == null ? runtimeError : error + "; " + runtimeError;
				}
				else
					runtime = null;
			}
			catch (Exception exception)
			{
				pending = true;
				cleanupFailed = true;
				error = error == null ? exception.Message : error + "; " + exception.Message;
			}
		}

		if (!pending && protocol == null && generation?.Backing == null && runtime == null)
		{
			generation = null;
			initialized = false;
			disposed = true;
			return true;
		}

		if (cleanupFailed)
			Fail();
		if (pending)
			TryLogCleanupError("VirtIO GPU cleanup pending: " + error);
		return false;
	}

	private void DisposeBacking(Generation owner)
	{
		if (owner.Backing == null || Interlocked.CompareExchange(ref owner.DisposeAttempted, 1, 0) != 0)
			return;
		try
		{
			owner.Backing.Dispose();
			owner.Backing = null;
		}
		catch
		{
			// IVirtIOMemory does not guarantee that an exception means release did
			// not occur. Keep the owner and runtime; never retry an ambiguous free.
			Fail();
		}
	}

	private void Fail()
	{
		failed = true;
		Device.Status = DeviceStatus.Error;
	}

	private static void EnsureRevocableFrameBufferSupported()
	{
		var architecture = HAL.PlatformArchitecture;
		if ((architecture & PlatformArchitecture.All) != architecture || architecture == PlatformArchitecture.None)
			throw new NotSupportedException("Revocable VirtIO framebuffers require a supported target architecture");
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

	private void EnsureOnline()
	{
		ThrowIfUnavailable();
		if (!initialized || Device.Status != DeviceStatus.Online)
			throw new InvalidOperationException("VirtIO GPU driver is not online");
	}

	private void ThrowIfUnavailable()
	{
		if (disposed || stopRequested)
			throw new ObjectDisposedException(nameof(VirtIOGPU));
		if (failed || Device.Status == DeviceStatus.Error)
			throw new InvalidOperationException("VirtIO GPU requires cleanup after a failed operation");
	}

	private sealed class Generation
	{
		internal readonly FrameBufferLifetime Lifetime = new FrameBufferLifetime();
		internal IVirtIOMemory Backing;
		internal FrameBuffer32 View;
		internal int DisposeAttempted;
	}

	/// <summary>
	/// Atomic active-user lease for one framebuffer generation. The low two bits
	/// hold lifecycle state and higher bits hold the user count. No monitor or
	/// blocking wait is used, so pair acquisition cannot deadlock.
	/// </summary>
	private sealed class FrameBufferLifetime
	{
		private const int Inactive = 0;
		private const int Active = 1;
		private const int Retired = 2;
		private const int UserIncrement = 4;
		private int state;

		internal FrameBufferLifetime() => EnsureRevocableFrameBufferSupported();

		internal void Activate()
		{
			if (Interlocked.CompareExchange(ref state, Active, Inactive) != Inactive)
				throw new InvalidOperationException("Framebuffer lifetime has already been activated or retired");
		}

		internal IDisposable Acquire()
		{
			while (true)
			{
				var current = Interlocked.CompareExchange(ref state, 0, 0);
				if ((current & 3) != Active)
					throw new ObjectDisposedException("The framebuffer backing is no longer live");
				if (current > int.MaxValue - UserIncrement)
					throw new InvalidOperationException("Framebuffer lifetime user limit exceeded");
				if (Interlocked.CompareExchange(ref state, current + UserIncrement, current) == current)
					return new Lease(this);
			}
		}

		internal bool TryRetireIdle()
		{
			while (true)
			{
				var current = Interlocked.CompareExchange(ref state, 0, 0);
				if ((current & 3) == Retired)
					return current == Retired;
				if (current >= UserIncrement)
					return false;
				if (Interlocked.CompareExchange(ref state, Retired, current) == current)
					return true;
			}
		}

		internal bool Retire()
		{
			while (true)
			{
				var current = Interlocked.CompareExchange(ref state, 0, 0);
				if ((current & 3) == Retired)
					return current == Retired;
				var retired = (current & ~3) | Retired;
				if (Interlocked.CompareExchange(ref state, retired, current) == current)
					return current < UserIncrement;
			}
		}

		private void Release()
		{
			while (true)
			{
				var current = Interlocked.CompareExchange(ref state, 0, 0);
				if (current < UserIncrement)
					throw new InvalidOperationException("Framebuffer lifetime lease was not acquired");
				if (Interlocked.CompareExchange(ref state, current - UserIncrement, current) == current)
					return;
			}
		}

		private sealed class Lease : IDisposable
		{
			private readonly FrameBufferLifetime owner;
			private int disposed;

			internal Lease(FrameBufferLifetime owner) => this.owner = owner;

			public void Dispose()
			{
				if (Interlocked.Exchange(ref disposed, 1) == 0)
					owner.Release();
			}
		}
	}

	private static uint CheckedSize(uint width, uint height)
	{
		if (width == 0 || height == 0)
			throw new ArgumentOutOfRangeException(nameof(width), "Invalid VirtIO GPU framebuffer dimensions");
		var pixels = (ulong)width * height;
		if (pixels > uint.MaxValue / BytesPerPixel)
			throw new ArgumentOutOfRangeException(nameof(width), "Invalid VirtIO GPU framebuffer dimensions");
		return (uint)pixels * BytesPerPixel;
	}
}
