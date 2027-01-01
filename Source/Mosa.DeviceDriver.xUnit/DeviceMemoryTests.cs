// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading.Tasks;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class DeviceMemoryTests
{
	[Theory]
	[InlineData(0ul, 1ul, 0ul, 0x1000u, 0u)]
	[InlineData(0x1003ul, 1ul, 0x1000ul, 0x1000u, 3u)]
	[InlineData(0x1FFEul, 4ul, 0x1000ul, 0x2000u, 0xFFEu)]
	[InlineData(0x2000ul, 0x1000ul, 0x2000ul, 0x1000u, 0u)]
	[InlineData(ulong.MaxValue - 0xFFEul, 0xFFEul, ulong.MaxValue - 0xFFFul, 0x1000u, 1u)]
	public void PageRangePreservesOffsetAndRoundsOutward(ulong address, ulong size, ulong expectedAddress, ulong expectedSize, uint expectedOffset)
	{
		Assert.True(DeviceMemoryMapping.TryGetPageRange(address, size, 0x1000, out var alignedAddress, out var alignedSize, out var offset));
		Assert.Equal(expectedAddress, alignedAddress);
		Assert.Equal(expectedSize, alignedSize);
		Assert.Equal(expectedOffset, offset);
	}

	[Theory]
	[InlineData(0x1000ul, 0ul, 0x1000u)]
	[InlineData(0x1000ul, 1ul, 0u)]
	[InlineData(0x1000ul, 1ul, 0x1800u)]
	[InlineData(ulong.MaxValue, 2ul, 0x1000u)]
	[InlineData(ulong.MaxValue - 0xFFEul, 0x1000ul, 0x1000u)]
	public void InvalidPageRangesAreRejected(ulong address, ulong size, uint pageSize)
	{
		Assert.False(DeviceMemoryMapping.TryGetPageRange(address, size, pageSize, out _, out _, out _));
	}

	[Theory]
	[InlineData(0x1000ul, 1ul, uint.MaxValue, true)]
	[InlineData(0xFFFFFFF0ul, 0x20ul, uint.MaxValue, false)]
	[InlineData(ulong.MaxValue - 0xFul, 0x10ul, ulong.MaxValue, true)]
	[InlineData(ulong.MaxValue - 0xEul, 0x10ul, ulong.MaxValue, false)]
	[InlineData(0x1000ul, 0ul, ulong.MaxValue, false)]
	public void AddressRangeChecksFullExtentAgainstPointerWidth(ulong address, ulong size, ulong limit, bool expected)
	{
		Assert.Equal(expected, DeviceAddressRange.TryValidate(address, size, limit, out var lastByte));
		if (expected)
			Assert.Equal(address + size - 1, lastByte);
	}

	[Fact]
	public void DmaBufferRejectsMappedExtentLargerThanCpuMapping()
	{
		Assert.Throws<ArgumentException>(() => new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 16), 0x2000, 16, 16, 32));
	}

	[Fact]
	public void DmaBufferKeepsDeviceAddressDistinctFromCpuAddress()
	{
		var buffer = CreateBuffer(0x1000, 0xABCDEF0000, 64);

		Assert.Equal(0x1000ul, buffer.Cpu.Address.ToUInt64());
		Assert.Equal(0xABCDEF0000ul, buffer.DeviceAddress);
		Assert.Equal(0xABCDEF0004ul, buffer.GetDeviceAddress(4, 8));
		buffer.Write32(4, 0x12345678);
		Assert.Equal(0x12345678u, buffer.Read32(4));
	}

	[Fact]
	public void DmaBufferRejectsOutOfRangeAndOverflowingAccess()
	{
		var buffer = CreateBuffer(0x1000, 0x2000, 16);

		Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Read32(14));
		Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Write64(12, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => buffer.GetDeviceAddress(15, 2));
		var exactEnd = CreateBuffer(0x1000, ulong.MaxValue - 15, 16);
		Assert.Equal(ulong.MaxValue, exactEnd.GetDeviceAddress(15, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => exactEnd.GetDeviceAddress(16, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => CreateBuffer(0x1000, ulong.MaxValue - 14, 16));
	}

	[Fact]
	public void DmaBufferValidatesMappingAndAlignment()
	{
		Assert.Throws<ArgumentException>(() => new DmaBuffer(new ConstrainedPointer(Pointer.Zero, 16), 0x2000, 16, 16, 16));
		Assert.Throws<ArgumentException>(() => new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 8), 0x2000, 16, 16, 16));
		Assert.Throws<ArgumentOutOfRangeException>(() => new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 16), 0x2000, 16, 3, 16));
		Assert.Throws<ArgumentException>(() => new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 16), 0x2001, 16, 16, 16));
		Assert.Throws<ArgumentOutOfRangeException>(() => new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 16), ulong.MaxValue, 16, 16, 16));
	}

	[Fact]
	public void DmaBufferDisposeReleasesExactlyOnceAndBlocksAccess()
	{
		var releases = 0;
		var buffer = new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 16), 0xABCDEF0000, 16, 16, 16, () => releases++);

		buffer.Dispose();
		buffer.Dispose();

		Assert.Equal(1, releases);
		Assert.True(buffer.IsDisposed);
		Assert.Throws<ObjectDisposedException>(() => buffer.Read8(0));
		Assert.Throws<ObjectDisposedException>(() => buffer.GetDeviceAddress(0, 1));
	}

	[Fact]
	public void FailedDmaReleaseCanBeRetriedButAccessRemainsBlocked()
	{
		var releases = 0;
		var buffer = new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 16), 0x2000, 16, 16, 16, () =>
		{
			releases++;
			if (releases == 1)
				throw new InvalidOperationException("Injected release failure");
		});

		Assert.Throws<InvalidOperationException>(() => buffer.Dispose());
		Assert.True(buffer.IsDisposed);
		Assert.Throws<ObjectDisposedException>(() => buffer.Read8(0));
		buffer.Dispose();
		Assert.Equal(2, releases);
		buffer.Dispose();
		Assert.Equal(2, releases);
	}

	[Fact]
	public void ConcurrentDisposeReleasesOnlyOnce()
	{
		var releases = 0;
		var buffer = new DmaBuffer(new ConstrainedPointer(new Pointer(0x1000), 16), 0x2000, 16, 16, 16, () => System.Threading.Interlocked.Increment(ref releases));
		var workers = new System.Threading.Thread[16];
		for (var index = 0; index < workers.Length; index++)
			workers[index] = new System.Threading.Thread(buffer.Dispose);
		foreach (var worker in workers)
			worker.Start();
		foreach (var worker in workers)
			Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

		Assert.Equal(1, releases);
	}

	[Fact]
	public async Task DirectBufferDisposeWaitsForInProgressRead()
	{
		var readStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var finishRead = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var disposeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var releases = 0;
		var buffer = new DmaBuffer(new ConstrainedPointer(new Pointer(0x78000000), 16), 0x2000, 16, 16, 16, () => releases++);
		HostMemory.BeforeRead8 = address =>
		{
			if (address != 0x78000000)
				return;
			readStarted.TrySetResult(true);
			finishRead.Task.GetAwaiter().GetResult();
		};
		try
		{
			var reader = Task.Run(() => buffer.Read8(0));
			await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.False(DmaBufferHostProbe.TryEnterLifetimeLock(buffer, 0));
			var disposer = Task.Run(() =>
			{
				disposeStarted.SetResult(true);
				buffer.Dispose();
			});
			await disposeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.False(DmaBufferHostProbe.TryEnterLifetimeLock(buffer, 0));
			Assert.Equal(0, releases);
			finishRead.SetResult(true);
			await reader.WaitAsync(TimeSpan.FromSeconds(10));
			await disposer.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.True(DmaBufferHostProbe.TryEnterLifetimeLock(buffer, 1000));
			Assert.Equal(1, releases);
			Assert.Throws<ObjectDisposedException>(() => buffer.Read8(0));
		}
		finally
		{
			HostMemory.BeforeRead8 = null;
			finishRead.TrySetResult(true);
		}
	}

	[Fact]
	public void HardwareResourcesRejectsNullOrShortMapping()
	{
		HAL.Set(new FakeHardwareAbstraction());
		var resources = new HardwareResources(new System.Collections.Generic.List<IOPortRegion>(), new System.Collections.Generic.List<AddressRegion>
		{
			new AddressRegion(new Pointer(0x1000), 16)
		}, (InterruptDescriptor?)null);
		Assert.Equal(16u, resources.GetMemory(0).Size);
		HAL.Set(new NullMappingHardwareAbstraction());
		Assert.Throws<InvalidOperationException>(() => resources.GetMemory(0));
	}

	[Fact]
	public void UnsupportedHalOperationsFailClosedWithoutChangingLegacyApi()
	{
		var hal = new FakeHardwareAbstraction();
		var buffer = CreateBuffer(0x1000, 0x2000, 16);

		Assert.Throws<NotSupportedException>(() => hal.AllocateDmaBuffer(16, 16));
		Assert.Throws<NotSupportedException>(() => hal.MapDeviceMemory(0x1000, 16, DeviceMemoryAttributes.Uncached));
		Assert.Throws<NotSupportedException>(() => hal.MemoryBarrier());
		Assert.Throws<NotSupportedException>(() => hal.SynchronizeDma(buffer, DmaDirection.Bidirectional));
		Assert.False(hal.TryGetTimestamp(out _, out _));
		Assert.Throws<NotSupportedException>(() => hal.AllocateDmaMemory(16, 16));
	}

	private static DmaBuffer CreateBuffer(ulong cpuAddress, ulong deviceAddress, uint size)
		=> new DmaBuffer(new ConstrainedPointer(new Pointer(cpuAddress), size), deviceAddress, size, 16, size);
}
