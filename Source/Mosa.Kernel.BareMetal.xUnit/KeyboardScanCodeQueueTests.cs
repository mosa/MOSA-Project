// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ISA;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class KeyboardScanCodeQueueTests
{
	[Fact]
	public void EmptyFullAndWraparoundPreserveFifoOrder()
	{
		var queue = new KeyboardScanCodeQueue();
		Assert.False(queue.TryDequeue(out _));
		for (var index = 0; index < 255; index++)
			Assert.True(queue.TryEnqueue((byte)index));
		Assert.False(queue.TryEnqueue(123));
		for (var index = 0; index < 128; index++)
		{
			Assert.True(queue.TryDequeue(out var value));
			Assert.Equal((byte)index, value);
		}
		for (var index = 0; index < 128; index++)
			Assert.True(queue.TryEnqueue((byte)(255 - index)));
		Assert.False(queue.TryEnqueue(123));
		for (var index = 128; index < 255; index++)
		{
			Assert.True(queue.TryDequeue(out var value));
			Assert.Equal((byte)index, value);
		}
		for (var index = 0; index < 128; index++)
		{
			Assert.True(queue.TryDequeue(out var value));
			Assert.Equal((byte)(255 - index), value);
		}
		Assert.False(queue.TryDequeue(out _));
	}

	[Fact]
	public void ConcurrentProducerAndConsumerPreserveEveryValueInOrder()
	{
		const int count = 100000;
		var queue = new KeyboardScanCodeQueue();
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
		var producer = Task.Run(() =>
		{
			for (var index = 0; index < count; index++)
			{
				while (!queue.TryEnqueue((byte)(index % 251)))
				{
					timeout.Token.ThrowIfCancellationRequested();
					System.Threading.Thread.Yield();
				}
			}
		});
		for (var index = 0; index < count; index++)
		{
			byte value;
			while (!queue.TryDequeue(out value))
			{
				timeout.Token.ThrowIfCancellationRequested();
				System.Threading.Thread.Yield();
			}
			Assert.Equal((byte)(index % 251), value);
		}
		producer.GetAwaiter().GetResult();
		Assert.False(queue.TryDequeue(out _));
	}

	[Fact]
	public void ProducerDoesNotWaitForReaderLock()
	{
		var queue = new KeyboardScanCodeQueue();
		var field = typeof(KeyboardScanCodeQueue).GetField("readerLock", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		Assert.NotNull(field);
		var readerLock = field.GetValue(queue);
		Assert.NotNull(readerLock);
		Task<bool> producer;
		lock (readerLock)
		{
			producer = Task.Run(() => queue.TryEnqueue(0x1e));
			Assert.True(producer.Wait(TimeSpan.FromSeconds(5)), "The interrupt producer waited for a reader.");
			Assert.True(producer.Result);
		}
		Assert.True(queue.TryDequeue(out var value));
		Assert.Equal(0x1e, value);
	}

	[Fact]
	public void ConcurrentConsumersReceiveEachQueuedValueOnce()
	{
		var queue = new KeyboardScanCodeQueue();
		for (var index = 0; index < 255; index++)
			Assert.True(queue.TryEnqueue((byte)index));
		var seen = new int[255];
		Parallel.For(0, 8, _ =>
		{
			while (queue.TryDequeue(out var value))
				Interlocked.Increment(ref seen[value]);
		});
		Assert.All(seen, count => Assert.Equal(1, count));
		Assert.False(queue.TryDequeue(out _));
	}
}
