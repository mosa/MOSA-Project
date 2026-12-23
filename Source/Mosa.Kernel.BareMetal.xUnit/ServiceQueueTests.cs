// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.IPC;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class ServiceQueueTests
{
	[Fact]
	public void ServiceIdentificationObjectEqualityMatchesOperators()
	{
		var id = new ServiceIdentification(0xF101, 2, 3);
		var equal = new ServiceIdentification(0xF101, 2, 3);
		var different = new ServiceIdentification(0xF101, 3, 3);

		Assert.True(id == equal);
		Assert.True(id.Equals((object)equal));
		Assert.Equal(id.GetHashCode(), equal.GetHashCode());
		Assert.True(id != different);
		Assert.False(id.Equals((object)different));
		Assert.False(id.Equals(null));
		Assert.False(id.Equals("different type"));
	}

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
		Parallel.For(0, count, value => Assert.True(queue.TryAdd(new Message(value))));

		var seen = new int[count];
		Parallel.For(0, 8, _ =>
		{
			while (endpoint.TryReceive(out var message))
				Interlocked.Increment(ref seen[(int)message.Data]);
		});
		Assert.All(seen, value => Assert.Equal(1, value));
		Assert.False(endpoint.TryReceive(out empty));
	}

	[Fact]
	public void CloseIncludesDequeuedRequestsButNotCompletedOnes()
	{
		var id = new ServiceIdentification(0xF104, 1, 0);
		var queue = new MessageQueue("test", id);
		Assert.True(ServiceQueueRegistry.TryRegister(queue));
		var owner = new Thread(1);
		var delivered = new SystemCallRequest(owner);
		var completed = new SystemCallRequest(owner);
		var queued = new SystemCallRequest(owner);
		Assert.True(queue.TryAdd(new Message(1, owner, delivered)));
		Assert.True(queue.TryAdd(new Message(2, owner, completed)));
		Assert.True(queue.TryAdd(new Message(3, owner, queued)));
		Assert.Same(delivered, queue.Pop().Request);
		queue.Complete(completed);

		Assert.True(ServiceQueueRegistry.TryUnregister(queue, out var requests));
		Assert.Equal(new[] { delivered, queued }, requests);
		Assert.Null(queue.Pop());
		Assert.False(queue.TryAdd(new Message(4)));
		Assert.False(ServiceQueueRegistry.TryUnregister(queue, out _));
		var replacement = new MessageQueue("new", id);
		Assert.True(ServiceQueueRegistry.TryRegister(replacement));
		Assert.False(ServiceQueueRegistry.TryUnregister(queue, out _));
		Assert.Same(replacement, ServiceQueueRegistry.Find(id));
		Assert.True(ServiceQueueRegistry.TryUnregister(replacement, out _));
	}

	[Fact]
	public void ConcurrentEnqueueAndCloseAccountsForEveryAcceptedRequest()
	{
		const int count = 512;
		for (var round = 0; round < 20; round++)
		{
			var queue = new MessageQueue("test", new ServiceIdentification(0xF105, 1, 0));
			Assert.True(ServiceQueueRegistry.TryRegister(queue));
			var owner = new Thread(1);
			var requests = Enumerable.Range(0, count).Select(_ => new SystemCallRequest(owner)).ToArray();
			var accepted = new bool[count];
			SystemCallRequest[] closed = null;
			Parallel.Invoke(
				() => Parallel.For(0, count, i => accepted[i] = queue.TryAdd(new Message(i, owner, requests[i]))),
				() => Assert.True(ServiceQueueRegistry.TryUnregister(queue, out closed)));
			Assert.Equal(accepted.Count(value => value), closed.Length);
			Assert.All(closed, request => Assert.True(accepted[Array.IndexOf(requests, request)]));
			Assert.Null(queue.Pop());
		}
	}
}
