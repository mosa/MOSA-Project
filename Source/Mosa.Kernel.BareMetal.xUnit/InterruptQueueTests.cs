// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class InterruptQueueTests
{
	[Fact]
	public void RepeatedInterruptsRemainQueuedAlongsideOtherVectors()
	{
		InterruptQueue.Initialize();
		InterruptQueue.Enqueue(1);
		InterruptQueue.Enqueue(2);
		InterruptQueue.Enqueue(3);
		Assert.Equal(1, InterruptQueue.Dequeue());
		InterruptQueue.Enqueue(1);
		InterruptQueue.Enqueue(1);
		InterruptQueue.Enqueue(2);
		Assert.Equal(5, InterruptQueue.GetLength());
		Assert.Equal(2, InterruptQueue.Dequeue());
		Assert.Equal(3, InterruptQueue.Dequeue());
		Assert.Equal(1, InterruptQueue.Dequeue());
		Assert.Equal(1, InterruptQueue.Dequeue());
		Assert.Equal(2, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
		Assert.Equal(0, InterruptQueue.GetLength());
	}

	[Fact]
	public void CoalescedNotificationsCanBeQueuedAgainAfterDequeue()
	{
		InterruptQueue.Initialize();
		InterruptQueue.EnqueueCoalesced(1);
		InterruptQueue.EnqueueCoalesced(2);
		InterruptQueue.EnqueueCoalesced(1);
		Assert.Equal(2, InterruptQueue.GetLength());
		Assert.Equal(1, InterruptQueue.Dequeue());
		InterruptQueue.EnqueueCoalesced(1);
		InterruptQueue.EnqueueCoalesced(1);
		Assert.Equal(2, InterruptQueue.Dequeue());
		Assert.Equal(1, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void CoalescingHandlesAllVectorsAndRepeatedInterruptStorms()
	{
		InterruptQueue.Initialize();
		for (var index = 0; index < 8196; index++)
			InterruptQueue.EnqueueCoalesced((uint)index);
		for (var index = 0; index < 100000; index++)
			InterruptQueue.EnqueueCoalesced((uint)(index % 8196));
		Assert.Equal(8196, InterruptQueue.GetLength());
		for (var index = 0; index < 8196; index++)
			Assert.Equal(index, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void ConcurrentCoalescedProducersScheduleOneNotificationPerVector()
	{
		InterruptQueue.Initialize();
		Parallel.For(0, 16384, index => InterruptQueue.EnqueueCoalesced((uint)(index % 1024)));
		Assert.Equal(1024, InterruptQueue.GetLength());
		var seen = new bool[1024];
		for (var index = 0; index < seen.Length; index++)
		{
			var vector = InterruptQueue.Dequeue();
			Assert.InRange(vector, 0, seen.Length - 1);
			Assert.False(seen[vector]);
			seen[vector] = true;
		}
		Assert.All(seen, Assert.True);
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void RemovingMatchingCoalescedTailPreservesEarlierInterruptsAndAllowsRequeue()
	{
		InterruptQueue.Initialize();
		InterruptQueue.EnqueueCoalesced(33);
		InterruptQueue.EnqueueCoalesced(47);
		InterruptQueue.EnqueueCoalesced(250);
		Assert.True(InterruptQueue.TryRemoveCoalescedTailPair(47, 250, 1));
		Assert.Equal(1, InterruptQueue.GetLength());
		InterruptQueue.EnqueueCoalesced(47);
		InterruptQueue.EnqueueCoalesced(250);
		Assert.Equal(33, InterruptQueue.Dequeue());
		Assert.Equal(47, InterruptQueue.Dequeue());
		Assert.Equal(250, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void RemovingMismatchedTailLeavesQueueUntouched()
	{
		InterruptQueue.Initialize();
		InterruptQueue.EnqueueCoalesced(33);
		InterruptQueue.EnqueueCoalesced(47);
		InterruptQueue.EnqueueCoalesced(250);
		Assert.False(InterruptQueue.TryRemoveCoalescedTailPair(47, 250, 0));
		Assert.False(InterruptQueue.TryRemoveCoalescedTailPair(250, 47, 1));
		Assert.Equal(33, InterruptQueue.Dequeue());
		Assert.Equal(47, InterruptQueue.Dequeue());
		Assert.Equal(250, InterruptQueue.Dequeue());
	}

	[Fact]
	public void RemovingCoalescedTailHandlesWrapAndRejectsOrdinaryEntries()
	{
		InterruptQueue.Initialize();
		for (var index = 0; index < 8195; index++)
			InterruptQueue.Enqueue(1);
		for (var index = 0; index < 8194; index++)
			Assert.Equal(1, InterruptQueue.Dequeue());

		InterruptQueue.EnqueueCoalesced(47);
		InterruptQueue.EnqueueCoalesced(250);
		Assert.True(InterruptQueue.TryRemoveCoalescedTailPair(47, 250, 1));
		InterruptQueue.Enqueue(47);
		InterruptQueue.Enqueue(250);
		Assert.False(InterruptQueue.TryRemoveCoalescedTailPair(47, 250, 1));
		Assert.Equal(1, InterruptQueue.Dequeue());
		Assert.Equal(47, InterruptQueue.Dequeue());
		Assert.Equal(250, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void CoalescedAndOrdinaryNotificationsKeepIndependentQueueEntries()
	{
		InterruptQueue.Initialize();
		InterruptQueue.Enqueue(0);
		InterruptQueue.EnqueueCoalesced(0);
		InterruptQueue.Enqueue(0);
		Assert.Equal(0, InterruptQueue.Dequeue());
		InterruptQueue.EnqueueCoalesced(0);
		Assert.Equal(0, InterruptQueue.Dequeue());
		InterruptQueue.EnqueueCoalesced(0);
		Assert.Equal(0, InterruptQueue.Dequeue());
		Assert.Equal(0, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void InterruptRacingWorkerSleepWakesWorkerAndRemainsQueued()
	{
		InterruptQueue.Initialize();
		using var sleepEntered = new ManualResetEventSlim();
		using var releaseSleep = new ManualResetEventSlim();
		using var producerStarted = new ManualResetEventSlim();
		var sleeping = 0;
		var wakes = 0;
		InterruptQueue.SetWorker(
			() => { Interlocked.Exchange(ref sleeping, 0); Interlocked.Increment(ref wakes); },
			() =>
			{
				Interlocked.Exchange(ref sleeping, 1);
				sleepEntered.Set();
				if (!releaseSleep.Wait(TimeSpan.FromSeconds(10)))
					throw new TimeoutException("Timed out waiting to release the worker sleep callback");
			});
		var worker = Task.Factory.StartNew(
			() => InterruptQueue.DequeueOrSleepWorker(),
			CancellationToken.None,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default);
		Task producer = null;
		try
		{
			Assert.True(sleepEntered.Wait(TimeSpan.FromSeconds(5)));
			producer = Task.Factory.StartNew(
				() =>
				{
					producerStarted.Set();
					InterruptQueue.EnqueueCoalesced(12);
					InterruptQueue.EnqueueCoalesced(12);
				},
				CancellationToken.None,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default);
			Assert.True(producerStarted.Wait(TimeSpan.FromSeconds(5)));
			Assert.False(producer.Wait(TimeSpan.FromMilliseconds(100)));
		}
		finally
		{
			releaseSleep.Set();
			Assert.True(worker.Wait(TimeSpan.FromSeconds(10)));
			if (producer != null)
				Assert.True(producer.Wait(TimeSpan.FromSeconds(10)));
		}

		Assert.Equal(-1, worker.Result);
		Assert.Equal(0, sleeping);
		Assert.Equal(1, wakes);
		Assert.Equal(12, InterruptQueue.DequeueOrSleepWorker());
		Assert.Equal(0, InterruptQueue.GetLength());
	}

	[Fact]
	public void CoalescedQueueOperationsDoNotAllocateAfterSetup()
	{
		InterruptQueue.Initialize();
		InterruptQueue.EnqueueCoalesced(1);
		InterruptQueue.Dequeue();
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var index = 0; index < 256; index++)
		{
			InterruptQueue.EnqueueCoalesced(1);
			InterruptQueue.EnqueueCoalesced(1);
			InterruptQueue.Dequeue();
		}
		var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
		Assert.Equal(0, allocated);
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void CoalescedEnqueueAndWakeCallbackDoNotAllocateAfterSetup()
	{
		InterruptQueue.Initialize();
		var wakeCount = 0;
		InterruptQueue.SetWorker(() => wakeCount++, null);
		InterruptQueue.EnqueueCoalesced(1);
		InterruptQueue.Dequeue();
		wakeCount = 0;

		var before = System.GC.GetAllocatedBytesForCurrentThread();
		var allDequeued = true;
		for (var index = 0; index < 256; index++)
		{
			InterruptQueue.EnqueueCoalesced(1);
			InterruptQueue.EnqueueCoalesced(1);
			allDequeued &= InterruptQueue.Dequeue() == 1;
		}

		var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
		Assert.Equal(0, allocated);
		Assert.Equal(256, wakeCount);
		Assert.True(allDequeued);
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void QueueWrapsWithoutReorderingAndRejectsOverflow()
	{
		InterruptQueue.Initialize();
		for (var index = 0; index < 8196; index++)
			InterruptQueue.Enqueue((uint)index);
		for (var index = 0; index < 4096; index++)
			Assert.Equal(index, InterruptQueue.Dequeue());
		for (var index = 4096; index < 8192; index++)
			InterruptQueue.Enqueue((uint)index);

		Assert.Equal(8196, InterruptQueue.GetLength());
		Assert.Throws<InvalidOperationException>(() => InterruptQueue.Enqueue(0));
		for (var index = 4096; index < 8196; index++)
			Assert.Equal(index, InterruptQueue.Dequeue());
		for (var index = 4096; index < 8192; index++)
			Assert.Equal(index, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
	}

	[Fact]
	public void ConcurrentProducersPreserveEveryInterruptOccurrence()
	{
		InterruptQueue.Initialize();
		Parallel.For(0, 8192, index => InterruptQueue.Enqueue((uint)(index % 2048)));
		Assert.Equal(8192, InterruptQueue.GetLength());
		var seen = new int[2048];
		for (var index = 0; index < 8192; index++)
		{
			var irq = InterruptQueue.Dequeue();
			Assert.InRange(irq, 0, seen.Length - 1);
			Interlocked.Increment(ref seen[irq]);
		}
		Assert.Equal(-1, InterruptQueue.Dequeue());
		Assert.All(seen, count => Assert.Equal(4, count));
	}

	[Fact]
	public void ConcurrentConsumersReceiveEachQueuedInterruptOnce()
	{
		InterruptQueue.Initialize();
		for (var index = 0; index < 2048; index++)
			InterruptQueue.Enqueue((uint)index);

		var seen = new int[2048];
		Parallel.For(0, 8, _ =>
		{
			int irq;
			while ((irq = InterruptQueue.Dequeue()) != -1)
			{
				Assert.InRange(irq, 0, seen.Length - 1);
				Interlocked.Increment(ref seen[irq]);
			}
		});
		Assert.All(seen, count => Assert.Equal(1, count));
		Assert.Equal(0, InterruptQueue.GetLength());
	}

	[Fact]
	public void RepeatedQueueOperationsDoNotAllocateAfterSetup()
	{
		InterruptQueue.Initialize();
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var index = 0; index < 256; index++)
			InterruptQueue.Enqueue(1);
		var allDequeued = true;
		for (var index = 0; index < 256; index++)
			allDequeued &= InterruptQueue.Dequeue() == 1;
		var after = System.GC.GetAllocatedBytesForCurrentThread();

		Assert.True(allDequeued);
		Assert.Equal(0, after - before);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(0x200u)]
	public void QueueOperationsPreserveInterruptState(uint state)
	{
		InterruptQueue.Initialize();
		Platform.Interrupt.State = state;
		InterruptQueue.Enqueue(1);
		Assert.Equal(state, Platform.Interrupt.State);
		Assert.Equal(1, InterruptQueue.GetLength());
		Assert.Equal(state, Platform.Interrupt.State);
		Assert.Equal(1, InterruptQueue.Dequeue());
		Assert.Equal(state, Platform.Interrupt.State);
		Assert.Throws<InvalidOperationException>(() => InterruptQueue.Enqueue(8196));
		Assert.Equal(state, Platform.Interrupt.State);
	}
}
