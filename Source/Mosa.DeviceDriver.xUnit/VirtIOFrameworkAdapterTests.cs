// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Graphics;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class VirtIOFrameworkAdapterTests
{
	public VirtIOFrameworkAdapterTests() => Mosa.DeviceSystem.HardwareAbstraction.HAL.Set(new FakeHardwareAbstraction());

	[Fact]
	public void NetworkLifecycleForwardsPacketsAndDisposesProtocolBeforeRuntime()
	{
		var runtime = new FakeRuntime();
		var protocol = new FakeNetProtocol(runtime.DisposeOrder);
		var driver = new VirtIONet(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);

		driver.Initialize();
		Assert.Equal("VIRTIO_NET", device.Name);
		Assert.Equal(DeviceStatus.Initializing, device.Status);
		Assert.False(driver.SendPacket(new byte[] { 1 }));
		driver.Probe();
		driver.Start();
		Assert.Equal(DeviceStatus.Online, device.Status);
		Assert.Equal(new byte[] { 2, 3, 4 }, driver.MACAddress);
		Assert.True(driver.SendPacket(new byte[] { 9, 1, 2 }, 1, 2));
		Assert.Equal((1u, 2u), protocol.LastSend);
		Assert.Equal(7, driver.ReceivePacket(new byte[8]));
		Assert.False(driver.SendPacket(null));
		Assert.Equal(-1, driver.ReceivePacket(null));

		var statistics = driver.GetStatistics();
		Assert.Equal(1ul, statistics.TransmitPackets);
		Assert.Equal(2ul, statistics.TransmitBytes);
		Assert.Equal(2ul, statistics.TransmitRejected);
		Assert.Equal(1ul, statistics.ReceivePackets);
		Assert.Equal(7ul, statistics.ReceiveBytes);
		Assert.Equal(1ul, statistics.ReceiveErrors);

		driver.Stop();

		Assert.Equal(new[] { "protocol", "runtime" }, runtime.DisposeOrder);
		Assert.Equal(DeviceStatus.Offline, device.Status);
		Assert.Null(driver.MACAddress);
		Assert.False(driver.SendPacket(new byte[] { 1 }));
		Assert.Equal(3ul, driver.GetStatistics().TransmitRejected);
		Assert.Throws<ObjectDisposedException>(() => driver.Start());
	}

	[Fact]
	public void NetworkInitializationFailureCleansUpAndDoesNotReleaseRuntimeEarly()
	{
		var runtime = new FakeRuntime();
		var protocol = new FakeNetProtocol(runtime.DisposeOrder) { InitializeError = new InvalidOperationException("init"), DisposeResult = false };
		var driver = new VirtIONet(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);

		Assert.Throws<InvalidOperationException>(() => driver.Initialize());

		Assert.Equal(DeviceStatus.Error, device.Status);
		Assert.Equal(1, protocol.DisposeCalls);
		Assert.Equal(0, runtime.DisposeCalls);
		protocol.DisposeResult = true;
		Assert.Throws<InvalidOperationException>(() => driver.Initialize());
		Assert.Equal(1, protocol.DisposeCalls);
		Assert.Equal(0, runtime.DisposeCalls);
		driver.Stop();
		Assert.Equal(new[] { "protocol", "protocol", "runtime" }, runtime.DisposeOrder);
	}

	[Fact]
	public void GpuResizeUsesSupportedEnabledScanout()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(640, 480);

		Assert.False(driver.TryResize());
		protocol.DisplaySize = (1280, 720);
		Assert.True(driver.TryResize());
		Assert.Equal((1280u, 720u), (driver.FrameBuffer.Width, driver.FrameBuffer.Height));
		Assert.False(driver.TryResize());
		protocol.DisplaySize = (5000, 720);
		Assert.False(driver.TryResize());
		Assert.Equal((1280u, 720u), (driver.FrameBuffer.Width, driver.FrameBuffer.Height));
		driver.Stop();
	}

	[Fact]
	public void GpuModeUpdateClipCopyAndRepeatedModeHaveSafeLifetime()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();

		driver.SetMode(4, 3);
		var firstBacking = runtime.Allocations[0];
		Assert.Equal((4u, 3u, firstBacking.DeviceAddress, 48u), protocol.LastCreate);
		Assert.Equal(4u, driver.FrameBuffer.Width);
		Assert.Equal(3u, driver.FrameBuffer.Height);
		driver.FrameBuffer.SetPixel(0x11223344, 1, 1);
		Assert.Equal(0x11223344u, firstBacking.Read32(20));
		driver.FrameBuffer.SetPixels(new uint[] { 1, 2, 3, 4 }, 2, 1, 2, 2);
		Assert.Equal(1u, firstBacking.Read32(24));
		Assert.Equal(2u, firstBacking.Read32(28));
		Assert.Equal(3u, firstBacking.Read32(40));
		Assert.Equal(4u, firstBacking.Read32(44));
		Assert.Throws<ArgumentOutOfRangeException>(() => driver.FrameBuffer.SetPixels(new uint[4], 3, 1, 2, 2));
		driver.Update(3, 2, 10, 10);
		Assert.Equal((3u, 2u, 1u, 1u, 4u, 3u), protocol.LastUpdate);
		Assert.Contains((firstBacking, VirtIODmaDirection.ToDevice), runtime.Synchronizations);
		driver.Update(4, 0, 1, 1);
		Assert.Equal(1, protocol.UpdateCalls);

		driver.CopyRectangle(0, 0, 1, 0, 3, 1);
		Assert.Equal(2, protocol.UpdateCalls);
		Assert.Equal((1u, 0u, 3u, 1u, 4u, 3u), protocol.LastUpdate);
		driver.SetMode(2, 2);
		var secondBacking = runtime.Allocations[1];
		Assert.Equal(new[] { "disable", "destroy" }, protocol.TeardownCalls);
		Assert.True(firstBacking.Disposed);
		Assert.False(secondBacking.Disposed);
		Assert.Equal(2u, driver.FrameBuffer.Width);
		Assert.Equal(2u, driver.FrameBuffer.Height);
		Assert.False(driver.SupportsHardwareCursor());
		Assert.Throws<NotSupportedException>(() => driver.DefineCursor(null));
		Assert.Throws<NotSupportedException>(() => driver.SetCursor(true, 0, 0));
		Assert.Throws<NotSupportedException>(() => driver.Disable());
		Assert.Throws<NotSupportedException>(() => driver.Enable());

		driver.Stop();
		Assert.True(secondBacking.Disposed);
		Assert.Equal("runtime", runtime.DisposeOrder[runtime.DisposeOrder.Count - 1]);
		Assert.Null(driver.FrameBuffer);
	}

	[Fact]
	public void GpuFailedTeardownRetainsBackingAndRuntimeForRetry()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var backing = runtime.Allocations[0];
		protocol.TeardownError = new InvalidOperationException("teardown");
		protocol.DisposeResult = false;

		driver.Stop();

		Assert.Equal(DeviceStatus.Error, device.Status);
		Assert.False(backing.Disposed);
		Assert.Equal(0, runtime.DisposeCalls);
		Assert.Null(driver.FrameBuffer);
		Assert.Equal(1, protocol.DisposeCalls);
		protocol.TeardownError = null;
		protocol.DisposeResult = true;
		driver.Stop();
		Assert.True(backing.Disposed);
		Assert.Equal(1, runtime.DisposeCalls);
	}

	[Fact]
	public void PartialResourceDestroyRetainsBackingUntilReset()
	{
		var protocol = new FakeGpuProtocol { DestroyError = new InvalidOperationException("unref") };
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var backing = runtime.Allocations[0];

		Assert.Throws<InvalidOperationException>(() => driver.SetMode(3, 3));

		Assert.False(backing.Disposed);
		Assert.Equal(0, backing.DisposeAttempts);
		Assert.Single(runtime.Allocations);
		Assert.Equal(DeviceStatus.Error, device.Status);
		driver.Stop();
		Assert.Equal(1, backing.DisposeAttempts);
		Assert.Equal(1, runtime.DisposeCalls);
	}

	[Fact]
	public void RetainedFrameBufferIsInvalidAfterModeChangeAndStop()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var oldFrameBuffer = driver.FrameBuffer;
		oldFrameBuffer.SetPixel(0x12345678, 0, 0);
		Assert.Equal(0x12345678u, oldFrameBuffer.GetPixel(0, 0));

		driver.SetMode(3, 3);
		Assert.Throws<ObjectDisposedException>(() => oldFrameBuffer.GetPixel(0, 0));
		Assert.Throws<ObjectDisposedException>(() => oldFrameBuffer.SetPixel(1, 0, 0));
		var current = driver.FrameBuffer;
		driver.Stop();
		Assert.Throws<ObjectDisposedException>(() => current.GetPixel(0, 0));
		Assert.Throws<ObjectDisposedException>(() => driver.CopyRectangle(0, 0, 1, 1, 1, 1));
	}

	[Fact]
	public void GpuCreationTimeoutRetainsBackingUntilConfirmedReset()
	{
		var runtime = new FakeRuntime();
		var transport = new FakeVirtIOProtocolTransport(16, 0);
		transport.OfferedFeatures[1] = 1;
		transport.Configuration[8] = 1;
		var wait = new FakeVirtIOProtocolWait();
		var device = new VirtIODevice(transport, wait, new VirtIOGPUFeaturePolicy(), 16);
		var protocol = new VirtIOGPUProtocol(device, wait, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering(), 16);
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var frameworkDevice = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		wait.Result = false;

		Assert.Throws<InvalidOperationException>(() => driver.SetMode(2, 2));
		var backing = runtime.Allocations[0];
		Assert.False(backing.Disposed);
		Assert.Equal(DeviceStatus.Error, frameworkDevice.Status);

		driver.Stop();
		Assert.False(backing.Disposed);
		wait.Result = true;
		driver.Stop();
		Assert.True(backing.Disposed);
	}

	[Fact]
	public void GpuErrorStateSkipsBestEffortCommandsAndSurvivesSuccessfulCleanup()
	{
		var protocol = new FakeGpuProtocol { CreateError = new InvalidOperationException("create") };
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();

		Assert.Throws<InvalidOperationException>(() => driver.SetMode(2, 2));
		var backing = runtime.Allocations[0];
		Assert.Equal(DeviceStatus.Error, device.Status);

		driver.Stop();

		Assert.Empty(protocol.TeardownCalls);
		Assert.Equal(1, protocol.DisposeCalls);
		Assert.True(backing.Disposed);
		Assert.Equal(1, runtime.DisposeCalls);
		Assert.Equal(DeviceStatus.Error, device.Status);
	}

	[Fact]
	public async Task BusyModeChangeLeavesOldGenerationUsableUntilReaderDrains()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var oldView = driver.FrameBuffer;
		var backing = runtime.Allocations[0];
		var readStarted = NewSignal();
		var finishRead = NewSignal();
		HostMemory.BeforeRead8 = address =>
		{
			if (address != backing.Cpu.Address.ToUInt64())
				return;
			readStarted.TrySetResult(true);
			finishRead.Task.GetAwaiter().GetResult();
		};
		try
		{
			var reader = Task.Run(() => oldView.GetPixel(0, 0));
			await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

			var busy = Assert.Throws<InvalidOperationException>(() => driver.SetMode(3, 3));

			Assert.Contains("retried", busy.Message, StringComparison.OrdinalIgnoreCase);
			Assert.Equal(DeviceStatus.Online, device.Status);
			Assert.False(backing.Disposed);
			Assert.Empty(protocol.TeardownCalls);
			Assert.Single(runtime.Allocations);
			finishRead.SetResult(true);
			await reader.WaitAsync(TimeSpan.FromSeconds(10));

			driver.SetMode(3, 3);
			Assert.True(backing.Disposed);
			Assert.Throws<ObjectDisposedException>(() => oldView.GetPixel(0, 0));
			driver.Stop();
		}
		finally
		{
			HostMemory.BeforeRead8 = null;
			finishRead.TrySetResult(true);
		}
	}

	[Fact]
	public async Task StopResetsWhileReaderIsActiveButReleasesBackingAfterDrain()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var oldView = driver.FrameBuffer;
		var backing = runtime.Allocations[0];
		var readStarted = NewSignal();
		var finishRead = NewSignal();
		HostMemory.BeforeRead8 = address =>
		{
			if (address != backing.Cpu.Address.ToUInt64())
				return;
			readStarted.TrySetResult(true);
			finishRead.Task.GetAwaiter().GetResult();
		};
		try
		{
			var reader = Task.Run(() => oldView.GetPixel(0, 0));
			await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

			driver.Stop();

			Assert.Equal(1, protocol.DisposeCalls);
			Assert.Equal(0, backing.DisposeAttempts);
			Assert.Equal(0, runtime.DisposeCalls);
			Assert.Equal(DeviceStatus.Offline, device.Status);
			Assert.Null(driver.FrameBuffer);
			Assert.Throws<ObjectDisposedException>(() => oldView.GetPixel(0, 0));

			finishRead.SetResult(true);
			await reader.WaitAsync(TimeSpan.FromSeconds(10));
			driver.Stop();
			Assert.Equal(1, backing.DisposeAttempts);
			Assert.Equal(1, runtime.DisposeCalls);
			driver.Stop();
			Assert.Equal(1, backing.DisposeAttempts);
			Assert.Equal(1, runtime.DisposeCalls);
		}
		finally
		{
			HostMemory.BeforeRead8 = null;
			finishRead.TrySetResult(true);
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task StopDefersBackingReleaseForWriteFillAndClear(int operation)
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var view = driver.FrameBuffer;
		var backing = runtime.Allocations[0];
		var writeStarted = NewSignal();
		var finishWrite = NewSignal();
		HostMemory.BeforeWrite8 = address =>
		{
			if (address != backing.Cpu.Address.ToUInt64())
				return;
			writeStarted.TrySetResult(true);
			finishWrite.Task.GetAwaiter().GetResult();
		};
		try
		{
			var writer = Task.Run(() =>
			{
				if (operation == 0)
					view.SetPixel(0x12345678, 0, 0);
				else if (operation == 1)
					view.FillRectangle(0x12345678, 0, 0, 2, 2);
				else
					view.ClearScreen(0x12345678);
			});
			await writeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

			driver.Stop();

			Assert.Equal(1, protocol.DisposeCalls);
			Assert.Equal(0, backing.DisposeAttempts);
			Assert.Equal(0, runtime.DisposeCalls);
			finishWrite.SetResult(true);
			await writer.WaitAsync(TimeSpan.FromSeconds(10));
			driver.Stop();
			Assert.Equal(1, backing.DisposeAttempts);
			Assert.Equal(1, runtime.DisposeCalls);
		}
		finally
		{
			HostMemory.BeforeWrite8 = null;
			finishWrite.TrySetResult(true);
		}
	}

	[Fact]
	public void PairAcquisitionFailureReleasesFirstLease()
	{
		var firstLease = new TrackingLease();
		var first = new FrameBuffer32(new ConstrainedPointer(new Pointer(0x70000000), 4), 1, 1, (x, y) => 0, () => firstLease);
		var second = new FrameBuffer32(new ConstrainedPointer(new Pointer(0x70001000), 4), 1, 1, (x, y) => 0, () => throw new ObjectDisposedException("revoked"));

		var exception = Record.Exception(() => first.CopyFrameBuffer(second));

		Assert.IsType<ObjectDisposedException>(exception);
		Assert.Equal(1, firstLease.DisposeCalls);
	}

	[Fact]
	public void AmbiguousBackingDisposeIsNeverRetriedAndRetainsRuntime()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var backing = runtime.Allocations[0];
		backing.ThrowAfterDispose = true;

		driver.Stop();
		driver.Stop();

		Assert.Equal(1, backing.DisposeAttempts);
		Assert.True(backing.Disposed);
		Assert.Equal(0, runtime.DisposeCalls);
		Assert.Equal(DeviceStatus.Error, device.Status);
	}

	[Fact]
	public void ParameterlessAdaptersFailClosedInsteadOfUsingLegacyImplementation()
	{
		var net = new VirtIONet();
		var gpu = new VirtIOGPU();
		CreateDevice(net);
		CreateDevice(gpu);

		Assert.Throws<NotSupportedException>(() => net.Initialize());
		Assert.Throws<NotSupportedException>(() => gpu.Initialize());
	}

	[Theory]
	[InlineData(PlatformArchitecture.X86)]
	[InlineData(PlatformArchitecture.X64)]
	[InlineData(PlatformArchitecture.ARM32)]
	[InlineData(PlatformArchitecture.ARM64)]
	public void RevocableGpuInitializationSupportsDeclaredTargets(PlatformArchitecture architecture)
	{
		var hal = new FakeHardwareAbstraction { Architecture = architecture };
		Mosa.DeviceSystem.HardwareAbstraction.HAL.Set(hal);
		var driver = new VirtIOGPU(_ => new FakeGpuProtocol(), _ => new FakeRuntime());
		var device = CreateDevice(driver);

		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);

		Assert.Equal(DeviceStatus.Online, device.Status);
		Assert.NotNull(driver.FrameBuffer);
		driver.Stop();
	}

	[Fact]
	public void FailureAndStopCannotBeUndoneByProbeOrStart()
	{
		var protocol = new FakeGpuProtocol();
		var runtime = new FakeRuntime();
		var driver = new VirtIOGPU(_ => protocol, _ => runtime);
		var device = CreateDevice(driver);
		driver.Initialize();
		driver.Probe();
		driver.Start();
		driver.SetMode(2, 2);
		var view = driver.FrameBuffer;
		protocol.CreateError = new InvalidOperationException("create");

		Assert.Throws<InvalidOperationException>(() => driver.SetMode(3, 3));
		Assert.Null(driver.FrameBuffer);
		driver.Probe();
		Assert.Equal(DeviceStatus.Error, device.Status);
		Assert.Throws<InvalidOperationException>(() => driver.Start());
		Assert.Throws<ObjectDisposedException>(() => view.GetPixel(0, 0));

		var netProtocol = new FakeNetProtocol { SendError = new InvalidOperationException("send") };
		var net = new VirtIONet(_ => netProtocol, _ => new FakeRuntime());
		var netDevice = CreateDevice(net);
		net.Initialize();
		net.Probe();
		net.Start();
		Assert.Throws<InvalidOperationException>(() => net.SendPacket(new byte[] { 1 }));
		net.Probe();
		Assert.Equal(DeviceStatus.Error, netDevice.Status);
		Assert.Throws<InvalidOperationException>(() => net.Start());
		net.Stop();
		Assert.Equal(DeviceStatus.Error, netDevice.Status);
	}

	private static TaskCompletionSource<bool> NewSignal() => new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

	private static Device CreateDevice(BaseDeviceDriver driver)
	{
		var device = new Device();
		driver.Setup(device);
		return device;
	}

	private sealed class TrackingLease : IDisposable
	{
		public int DisposeCalls { get; private set; }
		public void Dispose() => DisposeCalls++;
	}

	private sealed class FakeNetProtocol : IVirtIONetDeviceProtocol
	{
		private readonly List<string> disposeOrder;

		public FakeNetProtocol(List<string> disposeOrder = null) => this.disposeOrder = disposeOrder;

		public Exception InitializeError { get; set; }
		public Exception SendError { get; set; }
		public bool DisposeResult { get; set; } = true;
		public int DisposeCalls { get; private set; }
		public (uint Offset, uint Length) LastSend { get; private set; }
		public byte[] MACAddress => new byte[] { 2, 3, 4 };
		public void Initialize() { if (InitializeError != null) throw InitializeError; }
		public bool SendPacket(byte[] packet, uint offset, uint length)
		{
			if (SendError != null)
				throw SendError;
			LastSend = (offset, length);
			return true;
		}
		public int ReceivePacket(byte[] packet) => 7;
		public bool TryDispose(out string error) { DisposeCalls++; disposeOrder?.Add("protocol"); error = DisposeResult ? null : "retry"; return DisposeResult; }
	}

	private sealed class FakeGpuProtocol : IVirtIOGPUDeviceProtocol
	{
		public (uint Width, uint Height, ulong Address, uint Size) LastCreate { get; private set; }
		public (uint X, uint Y, uint Width, uint Height, uint FramebufferWidth, uint FramebufferHeight) LastUpdate { get; private set; }
		public int UpdateCalls { get; private set; }
		public Exception CreateError { get; set; }
		public Exception TeardownError { get; set; }
		public Exception DestroyError { get; set; }
		public bool DisposeResult { get; set; } = true;
		public int DisposeCalls { get; private set; }
		public (uint Width, uint Height)? DisplaySize { get; set; }
		public List<string> TeardownCalls { get; } = new List<string>();
		public bool IsResourceDestroyed => TeardownCalls.Count >= 2 && TeardownCalls[0] == "disable" && TeardownCalls[1] == "destroy";
		public void Initialize() { }
		public bool TryGetDisplaySize(out uint width, out uint height)
		{
			width = DisplaySize?.Width ?? 0;
			height = DisplaySize?.Height ?? 0;
			return DisplaySize.HasValue;
		}
		public void CreateResource(uint width, uint height, ulong backingAddress, uint backingSize)
		{
			if (CreateError != null)
				throw CreateError;
			LastCreate = (width, height, backingAddress, backingSize);
		}
		public void Update(uint x, uint y, uint width, uint height, uint framebufferWidth, uint framebufferHeight) { UpdateCalls++; LastUpdate = (x, y, width, height, framebufferWidth, framebufferHeight); }
		public void DisableScanout() { if (TeardownError != null) throw TeardownError; TeardownCalls.Add("disable"); }
		public void DestroyResource()
		{
			if (TeardownError != null)
				throw TeardownError;
			TeardownCalls.Add("destroy");
			if (DestroyError != null)
				throw DestroyError;
		}
		public bool TryDispose(out string error) { DisposeCalls++; error = DisposeResult ? null : "reset failed"; return DisposeResult; }
	}

	private sealed class FakeRuntime : IVirtIOFrameworkRuntime
	{
		private ulong nextAddress = 0x10000000;
		private ulong nextCpuAddress = 0x80000000;
		public List<FakeFrameBufferMemory> Allocations { get; } = new List<FakeFrameBufferMemory>();
		public List<string> DisposeOrder { get; } = new List<string>();
		public List<(IVirtIOMemory Memory, VirtIODmaDirection Direction)> Synchronizations { get; } = new List<(IVirtIOMemory, VirtIODmaDirection)>();
		public int DisposeCalls { get; private set; }
		public IVirtIOTransport Transport => null;
		public IVirtIOInitializationWait Wait => null;
		public IVirtIOMemoryAllocator Allocator => null;
		public IVirtIOMemoryOrdering Ordering => new FakeOrdering(this);
		public IVirtIOMemory AllocateFrameBuffer(uint size, uint alignment)
		{
			var memory = new FakeFrameBufferMemory(size, nextAddress, nextCpuAddress);
			nextAddress += 0x10000;
			nextCpuAddress += 0x10000;
			Allocations.Add(memory);
			return memory;
		}
		public bool TryDispose(out string error) { DisposeCalls++; DisposeOrder.Add("runtime"); error = null; return true; }
	}

	private sealed class FakeOrdering : IVirtIOMemoryOrdering
	{
		private readonly FakeRuntime runtime;
		public FakeOrdering(FakeRuntime runtime) => this.runtime = runtime;
		public void Release() { }
		public void Acquire() { }
		public void Synchronize(IVirtIOMemory memory, VirtIODmaDirection direction) => runtime.Synchronizations.Add((memory, direction));
	}

	private sealed class FakeFrameBufferMemory : IVirtIOMemory, IVirtIOFrameBufferMemory
	{
		public FakeFrameBufferMemory(uint size, ulong deviceAddress, ulong cpuAddress)
		{
			DeviceAddress = deviceAddress;
			Size = size;
			Cpu = new ConstrainedPointer(new Pointer(cpuAddress), size);
		}
		public ulong DeviceAddress { get; }
		public uint Size { get; }
		public uint Alignment => 4096;
		public bool Disposed { get; private set; }
		public int DisposeAttempts { get; private set; }
		public bool ThrowAfterDispose { get; set; }
		public ConstrainedPointer Cpu { get; }
		public byte Read8(uint offset) { ThrowIfDisposed(); return Cpu.Read8(offset); }
		public ushort Read16(uint offset) { ThrowIfDisposed(); return Cpu.Read16(offset); }
		public uint Read32(uint offset) { ThrowIfDisposed(); return Cpu.Read32(offset); }
		public ulong Read64(uint offset) { ThrowIfDisposed(); return Cpu.Read64(offset); }
		public void Write8(uint offset, byte value) { ThrowIfDisposed(); Cpu.Write8(offset, value); }
		public void Write16(uint offset, ushort value) { ThrowIfDisposed(); Cpu.Write16(offset, value); }
		public void Write32(uint offset, uint value) { ThrowIfDisposed(); Cpu.Write32(offset, value); }
		public void Write64(uint offset, ulong value) { ThrowIfDisposed(); Cpu.Write64(offset, value); }
		public void Clear() { ThrowIfDisposed(); for (var index = 0u; index < Size; index++) Cpu.Write8(index, 0); }
		public void Dispose()
		{
			DisposeAttempts++;
			Disposed = true;
			if (ThrowAfterDispose)
				throw new InvalidOperationException("Injected ambiguous backing release");
		}
		private void ThrowIfDisposed() { if (Disposed) throw new ObjectDisposedException(nameof(FakeFrameBufferMemory)); }
	}
}
