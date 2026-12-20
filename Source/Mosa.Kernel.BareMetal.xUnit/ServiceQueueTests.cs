// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.IPC;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class ServiceQueueTests
{
	[Fact]
	public void ConcurrentRegistrationAllowsOnlyOneQueueForAnIdentifier()
	{
		var id = new ServiceIdentification(0xF101, 2, 3);
		var queues = Enumerable.Range(0, 64).Select(_ => new MessageQueue("test", id)).ToArray();
		var results = new bool[queues.Length];
		Parallel.For(0, queues.Length, index => results[index] = ServiceQueueRegistry.TryRegister(queues[index]));

		Assert.Equal(1, results.Count(result => result));
		Assert.Same(queues[Array.IndexOf(results, true)], ServiceQueueRegistry.Find(id));
		Assert.Null(ServiceQueueRegistry.Find(new ServiceIdentification(0xF102, 2, 3)));
	}

	[Fact]
	public void EndpointReceivesEveryMessageOnceFromConcurrentProducers()
	{
		const int count = 2048;
		var queue = new MessageQueue("test", new ServiceIdentification(0xF103, 1, 0));
		var endpoint = new ServiceEndpoint(queue);
		Assert.False(endpoint.TryReceive(out var empty));
		Assert.Null(empty);
		Parallel.For(0, count, value => queue.Add(new Message(value)));

		var seen = new int[count];
		Parallel.For(0, 8, _ =>
		{
			while (endpoint.TryReceive(out var message))
				Interlocked.Increment(ref seen[(int)message.Data]);
		});
		Assert.All(seen, value => Assert.Equal(1, value));
		Assert.False(endpoint.TryReceive(out empty));
	}
}
