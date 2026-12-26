// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOHalAdapterTests
{
	[Fact]
	public void HalAllocatorReturnsBoundedMemoryWithDistinctDeviceAddress()
	{
		var hal = new AdapterHardwareAbstraction();
		hal.NextDeviceAddress = 0xABCDEF0000;
		var allocator = new VirtIOHalMemoryAllocator(hal);

		var memory = allocator.Allocate(64, 16);

		var dma = Assert.IsType<VirtIODmaMemory>(memory);
		Assert.Equal(0xABCDEF0000ul, dma.DeviceAddress);
		Assert.NotEqual(dma.DeviceAddress, hal.LastCpuAddress);
		Assert.Equal(64u, dma.Size);
		Assert.Equal(16u, dma.Alignment);
		dma.Write32(4, 0x12345678);
		Assert.Equal(0x12345678u, dma.Read32(4));
		Assert.Throws<ArgumentOutOfRangeException>(() => dma.Read64(60));
		Assert.Equal(1, hal.AllocateCalls);
		Assert.Equal(64u, hal.LastSize);
		Assert.Equal(16u, hal.LastAlignment);
	}

	[Fact]
	public void HalAllocatorRejectsInvalidRequestsBeforeCallingHal()
	{
		var hal = new AdapterHardwareAbstraction();
		var allocator = new VirtIOHalMemoryAllocator(hal);

		Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Allocate(0, 16));
		Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Allocate(16, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => allocator.Allocate(16, 3));
		Assert.Equal(0, hal.AllocateCalls);
	}

	[Fact]
	public void HalAllocatorRejectsMalformedResultsAndReleasesThem()
	{
		var hal = new AdapterHardwareAbstraction { ReturnedSizeDelta = -1 };
		var allocator = new VirtIOHalMemoryAllocator(hal);

		Assert.Throws<InvalidOperationException>(() => allocator.Allocate(16, 16));
		Assert.Equal(1, hal.ReleaseCalls);

		hal = new AdapterHardwareAbstraction { ReturnedSizeDelta = 0, NextDeviceAddress = 0x2001 };
		Assert.Throws<ArgumentException>(() => new VirtIOHalMemoryAllocator(hal).Allocate(16, 16));
	}

	[Fact]
	public void AllocationValidationAndCleanupFailureRetainsRetryableMemoryAndErrors()
	{
		var hal = new AdapterHardwareAbstraction { ReturnedSizeDelta = -1, FailFirstRelease = true };
		var allocator = new VirtIOHalMemoryAllocator(hal);

		var exception = Assert.Throws<VirtIOHalMemoryAllocationException>(() => allocator.Allocate(16, 16));

		Assert.NotNull(exception.Memory);
		Assert.NotNull(exception.ValidationError);
		Assert.NotNull(exception.CleanupError);
		Assert.Throws<ObjectDisposedException>(() => exception.Memory.Read8(0));
		exception.Memory.Dispose();
		Assert.Equal(2, hal.ReleaseCalls);
	}

	[Fact]
	public void OrderingRejectsBufferAllocatedByDifferentHal()
	{
		var first = new AdapterHardwareAbstraction();
		var second = new AdapterHardwareAbstraction();
		var memory = new VirtIOHalMemoryAllocator(first).Allocate(16, 16);
		var ordering = new VirtIOHalMemoryOrdering(second);

		Assert.Throws<ArgumentException>(() => ordering.Synchronize(memory, VirtIODmaDirection.ToDevice));
		Assert.Empty(second.SynchronizedDirections);
		memory.Dispose();
	}

	[Fact]
	public void AdapterDisposesOwnedBufferAndBlocksFurtherAccess()
	{
		var hal = new AdapterHardwareAbstraction();
		var memory = new VirtIOHalMemoryAllocator(hal).Allocate(16, 16);

		memory.Dispose();
		memory.Dispose();

		Assert.Equal(1, hal.ReleaseCalls);
		Assert.Throws<ObjectDisposedException>(() => memory.Read8(0));
		Assert.Throws<ObjectDisposedException>(() => memory.Write8(0, 1));
		Assert.Throws<ObjectDisposedException>(() => memory.Clear());
	}

	[Fact]
	public void FailedBufferReleaseCanBeRetriedThroughAdapter()
	{
		var hal = new AdapterHardwareAbstraction { FailFirstRelease = true };
		var memory = new VirtIOHalMemoryAllocator(hal).Allocate(16, 16);

		Assert.Throws<InvalidOperationException>(() => memory.Dispose());
		Assert.Throws<ObjectDisposedException>(() => memory.Read8(0));
		memory.Dispose();
		Assert.Equal(2, hal.ReleaseCalls);
	}

	[Fact]
	public void OrderingForwardsBarriersDirectionsAndRejectsForeignMemory()
	{
		var hal = new AdapterHardwareAbstraction();
		var ordering = new VirtIOHalMemoryOrdering(hal);
		var memory = new VirtIOHalMemoryAllocator(hal).Allocate(16, 16);

		ordering.Release();
		ordering.Acquire();
		ordering.Synchronize(memory, VirtIODmaDirection.ToDevice);
		ordering.Synchronize(memory, VirtIODmaDirection.FromDevice);
		ordering.Synchronize(memory, VirtIODmaDirection.Bidirectional);

		Assert.Equal(2, hal.BarrierCalls);
		Assert.Equal(new[] { DmaDirection.ToDevice, DmaDirection.FromDevice, DmaDirection.Bidirectional }, hal.SynchronizedDirections);
		Assert.All(hal.SynchronizedBuffers, buffer => Assert.Equal(0x2000ul, buffer.DeviceAddress));
		Assert.Throws<ArgumentException>(() => ordering.Synchronize(new FakeVirtIOMemory(16, 0x2000), VirtIODmaDirection.ToDevice));
		Assert.Throws<ArgumentOutOfRangeException>(() => ordering.Synchronize(memory, (VirtIODmaDirection)100));
		memory.Dispose();
		Assert.Throws<ObjectDisposedException>(() => ordering.Synchronize(memory, VirtIODmaDirection.ToDevice));
	}

	[Fact]
	public async Task ConcurrentSynchronizationAndDisposeNeverReleaseDuringSync()
	{
		var hal = new AdapterHardwareAbstraction();
		var memory = new VirtIOHalMemoryAllocator(hal).Allocate(16, 16);
		var ordering = new VirtIOHalMemoryOrdering(hal);
		var syncStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var finishSync = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var disposeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		hal.SyncStarted = syncStarted;
		hal.FinishSync = finishSync;
		var synchronizer = Task.Run(() => ordering.Synchronize(memory, VirtIODmaDirection.FromDevice));
		await syncStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		try
		{
			Assert.False(DmaBufferHostProbe.TryEnterLock(memory, typeof(VirtIODmaMemory), 0));
			var disposer = Task.Run(() =>
			{
				disposeStarted.SetResult(true);
				memory.Dispose();
			});
			await disposeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.False(DmaBufferHostProbe.TryEnterLock(memory, typeof(VirtIODmaMemory), 0));
			finishSync.SetResult(true);
			await synchronizer.WaitAsync(TimeSpan.FromSeconds(10));
			await disposer.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.True(DmaBufferHostProbe.TryEnterLock(memory, typeof(VirtIODmaMemory), 1000));
		}
		finally
		{
			finishSync.TrySetResult(true);
			await synchronizer.WaitAsync(TimeSpan.FromSeconds(10));
		}

		Assert.Equal(1, hal.ReleaseCalls);
		Assert.Throws<ObjectDisposedException>(() => memory.Read8(0));
	}

	[Fact]
	public void UnsupportedHalOperationsRemainFailClosed()
	{
		var hal = new FakeHardwareAbstraction();
		var allocator = new VirtIOHalMemoryAllocator(hal);
		var ordering = new VirtIOHalMemoryOrdering(hal);

		Assert.Throws<NotSupportedException>(() => allocator.Allocate(16, 16));
		Assert.Throws<NotSupportedException>(() => ordering.Release());
		Assert.Throws<NotSupportedException>(() => ordering.Acquire());
	}

	private class AdapterHardwareAbstraction : FakeHardwareAbstraction
	{
		private static ulong nextCpuAddress = 0x10000000;
		private static readonly object AddressSync = new object();

		public ulong NextDeviceAddress { get; set; } = 0x2000;

		public int ReturnedSizeDelta { get; set; }

		public int AllocateCalls { get; private set; }

		public int ReleaseCalls { get; private set; }

		public int BarrierCalls { get; private set; }

		public bool FailFirstRelease { get; set; }

		public uint LastSize { get; private set; }

		public uint LastAlignment { get; private set; }

		public ulong LastCpuAddress { get; private set; }

		public TaskCompletionSource<bool> SyncStarted { get; set; }

		public TaskCompletionSource<bool> FinishSync { get; set; }

		public List<DmaDirection> SynchronizedDirections { get; } = new List<DmaDirection>();

		public List<DmaBuffer> SynchronizedBuffers { get; } = new List<DmaBuffer>();

		public override DmaBuffer AllocateDmaBuffer(uint size, uint alignment)
		{
			AllocateCalls++;
			LastSize = size;
			LastAlignment = alignment;
			lock (AddressSync)
			{
				LastCpuAddress = nextCpuAddress;
				nextCpuAddress += 0x10000;
			}
			var returnedSize = (uint)((int)size + ReturnedSizeDelta);
			return new DmaBuffer(new ConstrainedPointer(new Pointer(LastCpuAddress), returnedSize), NextDeviceAddress, returnedSize, alignment, returnedSize, Release);
		}

		public override void MemoryBarrier() => BarrierCalls++;

		public override void SynchronizeDma(DmaBuffer buffer, DmaDirection direction)
		{
			SynchronizedBuffers.Add(buffer);
			SynchronizedDirections.Add(direction);
			if (SyncStarted != null)
			{
				SyncStarted.TrySetResult(true);
				FinishSync.Task.GetAwaiter().GetResult();
			}
		}

		internal void Release()
		{
			ReleaseCalls++;
			if (FailFirstRelease)
			{
				FailFirstRelease = false;
				throw new InvalidOperationException("Injected DMA release failure");
			}
		}
	}

}
