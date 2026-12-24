// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.VMware;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class VMXNET3EventQueueTests
{
	[Fact]
	public void CapturesAndCoalescesEventsUntilDrained()
	{
		var queue = new VMXNET3EventQueue();

		queue.Capture(0x80000005);
		queue.Capture(0x00000006);

		Assert.Equal(0x80000007u, queue.Drain());
		Assert.Equal(0u, queue.Drain());

		queue.Capture(0x10);
		Assert.Equal(0x10u, queue.Drain());
	}

	[Fact]
	public void CaptureDoesNotAllocate()
	{
		var queue = new VMXNET3EventQueue();

		queue.Capture(1);
		queue.Drain();

		var before = System.GC.GetAllocatedBytesForCurrentThread();

		for (var index = 0; index < 1000; index++)
			queue.Capture(0x8000001F);

		var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.Equal(0, allocated);
		Assert.Equal(0x8000001Fu, queue.Drain());
	}

	[Fact]
	public async Task ConcurrentCapturesDoNotLoseDistinctEventBits()
	{
		var queue = new VMXNET3EventQueue();
		var tasks = Enumerable.Range(0, 32).Select(index => Task.Run(() => queue.Capture(1u << index))).ToArray();

		await Task.WhenAll(tasks);

		Assert.Equal(uint.MaxValue, queue.Drain());
	}

	[Fact]
	public async Task ConcurrentDrainAndCaptureRetainEveryDistinctEvent()
	{
		var queue = new VMXNET3EventQueue();
		using var start = new System.Threading.ManualResetEventSlim();
		var observed = 0u;
		var producer = Task.Run(() =>
		{
			start.Wait();

			for (var index = 0; index < 32; index++)
			{
				queue.Capture(1u << index);
				System.Threading.Thread.Yield();
			}
		});

		start.Set();

		while (!producer.IsCompleted)
		{
			observed |= queue.Drain();
			System.Threading.Thread.Yield();
		}

		await producer;
		observed |= queue.Drain();

		Assert.Equal(uint.MaxValue, observed);
	}
}
