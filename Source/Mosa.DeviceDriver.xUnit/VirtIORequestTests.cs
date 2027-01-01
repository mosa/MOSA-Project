// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIORequestTests
{
	[Fact]
	public void RequestRejectsQueueOwnedByAnotherDeviceBeforeSubmission()
	{
		var firstTransport = new FakeVirtIOProtocolTransport(1, 0);
		var secondTransport = new FakeVirtIOProtocolTransport(1, 0);
		firstTransport.OfferedFeatures[1] = 1;
		secondTransport.OfferedFeatures[1] = 1;
		var firstWait = new FakeVirtIOProtocolWait();
		var secondWait = new FakeVirtIOProtocolWait();
		var first = new VirtIODevice(firstTransport, firstWait, 16);
		var second = new VirtIODevice(secondTransport, secondWait, 16);
		first.Reset();
		second.Reset();
		first.Initialize(CreateFeatures(), device => device.CreateQueue(0, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering()));
		second.Initialize(CreateFeatures(), device => device.CreateQueue(0, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering()));
		var foreignQueue = first.Queues[0];
		var operations = secondTransport.Operations.Count;
		var buffer = new FakeVirtIOMemory(16, 0x1000);

		Assert.Throws<ArgumentException>(() => VirtIORequest.SubmitAndWait(second, foreignQueue, new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, secondWait, 16));

		Assert.Equal(operations, secondTransport.Operations.Count);
		Assert.True(first.IsActive);
		Assert.True(second.IsActive);
		Assert.Equal(0, foreignQueue.Queue.AvailableIndex);
		first.Dispose();
		second.Dispose();
	}

	[Fact]
	public void RequestRejectsUnownedCompatibilityQueue()
	{
		var transport = new FakeVirtIOProtocolTransport(1, 0);
		transport.OfferedFeatures[1] = 1;
		var wait = new FakeVirtIOProtocolWait();
		var device = new VirtIODevice(transport, wait, 16);
		device.Reset();
		device.Initialize(CreateFeatures(), current => current.CreateQueue(0, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering()));
		var queue = new VirtIODeviceQueue(0, new VirtIOQueue(8, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering()));
		var buffer = new FakeVirtIOMemory(16, 0x1000);

		Assert.Throws<ArgumentException>(() => VirtIORequest.SubmitAndWait(device, queue, new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, wait, 16));

		Assert.True(device.IsActive);
		device.Dispose();
		queue.Queue.Dispose();
	}

	private static VirtIOFeatureSet CreateFeatures()
	{
		var features = new VirtIOFeatureSet();
		features.Set(VirtIODevice.Version1Feature);
		return features;
	}
}
