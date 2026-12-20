// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class InterruptQueueTests
{
	[Fact]
	public void DequeuedInterruptCanBeQueuedAgainWhileOthersRemain()
	{
		InterruptQueue.Setup();
		InterruptQueue.Enqueue(1);
		InterruptQueue.Enqueue(2);
		InterruptQueue.Enqueue(3);
		Assert.Equal(1, InterruptQueue.Dequeue());
		InterruptQueue.Enqueue(1);
		InterruptQueue.Enqueue(1);
		InterruptQueue.Enqueue(2);
		Assert.Equal(3, InterruptQueue.GetLength());
		Assert.Equal(2, InterruptQueue.Dequeue());
		Assert.Equal(3, InterruptQueue.Dequeue());
		Assert.Equal(1, InterruptQueue.Dequeue());
		Assert.Equal(-1, InterruptQueue.Dequeue());
		Assert.Equal(0, InterruptQueue.GetLength());
	}

	[Fact]
	public void ConcurrentProducersCoalesceWithoutLosingDistinctInterrupts()
	{
		InterruptQueue.Setup();
		Parallel.For(0, 8192, index => InterruptQueue.Enqueue((uint)(index % 2048)));
		Assert.Equal(2048, InterruptQueue.GetLength());
		var seen = new bool[2048];
		for (var index = 0; index < seen.Length; index++)
		{
			var irq = InterruptQueue.Dequeue();
			Assert.InRange(irq, 0, seen.Length - 1);
			Assert.False(seen[irq]);
			seen[irq] = true;
		}
		Assert.Equal(-1, InterruptQueue.Dequeue());
		Assert.All(seen, Assert.True);
	}

	[Fact]
	public void ConcurrentConsumersReceiveEachQueuedInterruptOnce()
	{
		InterruptQueue.Setup();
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

	[Theory]
	[InlineData(0u)]
	[InlineData(0x200u)]
	public void QueueOperationsPreserveInterruptState(uint state)
	{
		InterruptQueue.Setup();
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
