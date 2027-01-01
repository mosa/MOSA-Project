// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOProtocolDisposalTests
{
	[Fact]
	public void NetworkResetFailureRetainsPacketBuffersUntilConfirmedReset()
	{
		var fixture = new NetworkFixture();
		fixture.Protocol.Initialize();
		fixture.Transport.FailReset = true;

		Assert.False(fixture.Protocol.TryDispose(out var error));
		Assert.Contains("reset", error, StringComparison.OrdinalIgnoreCase);
		Assert.All(fixture.Allocator.Allocations, memory => Assert.False(memory.Disposed));

		fixture.Transport.FailReset = false;
		Assert.True(fixture.Protocol.TryDispose(out error), error);
		Assert.All(fixture.Allocator.Allocations, memory => Assert.True(memory.Disposed));
	}

	[Fact]
	public void NetworkDisposalAttemptsEveryPayloadBufferAndRetriesOnlyFailedRelease()
	{
		var fixture = new NetworkFixture();
		fixture.Protocol.Initialize();
		var allocations = fixture.Allocator.Allocations;
		allocations[6].ThrowOnceOnDispose = true;

		Assert.False(fixture.Protocol.TryDispose(out var error));
		Assert.Contains("receive", error, StringComparison.OrdinalIgnoreCase);
		Assert.False(allocations[6].Disposed);
		Assert.All(allocations.GetRange(0, 6), memory => Assert.True(memory.Disposed));
		Assert.All(allocations.GetRange(7, allocations.Count - 7), memory => Assert.True(memory.Disposed));

		Assert.True(fixture.Protocol.TryDispose(out error), error);
		Assert.True(allocations[6].Disposed);
		Assert.Equal(2, allocations[6].DisposeAttempts);
		Assert.Equal(1, allocations[7].DisposeAttempts);
		Assert.Equal(1, allocations[^1].DisposeAttempts);
	}

	[Fact]
	public void GpuDisposalAttemptsBothCommandBuffersAndRetriesOnlyFailedRelease()
	{
		var fixture = new GpuFixture();
		fixture.Protocol.Initialize();
		var allocations = fixture.Allocator.Allocations;
		allocations[3].ThrowOnceOnDispose = true;

		Assert.False(fixture.Protocol.TryDispose(out var error));
		Assert.Contains("request", error, StringComparison.OrdinalIgnoreCase);
		Assert.False(allocations[3].Disposed);
		Assert.True(allocations[4].Disposed);

		Assert.True(fixture.Protocol.TryDispose(out error), error);
		Assert.True(allocations[3].Disposed);
		Assert.Equal(2, allocations[3].DisposeAttempts);
		Assert.Equal(1, allocations[4].DisposeAttempts);
	}

	[Fact]
	public void PayloadBuffersRemainOwnedUntilQueueDisposalCompletes()
	{
		var fixture = new NetworkFixture();
		fixture.Protocol.Initialize();
		var allocations = fixture.Allocator.Allocations;
		allocations[0].ThrowOnceOnDispose = true;

		Assert.False(fixture.Protocol.TryDispose(out var error));

		Assert.False(string.IsNullOrEmpty(error));
		Assert.All(allocations.GetRange(6, allocations.Count - 6), memory => Assert.False(memory.Disposed));
		Assert.True(fixture.Protocol.TryDispose(out error), error);
		Assert.All(allocations, memory => Assert.True(memory.Disposed));
		Assert.Equal(2, allocations[0].DisposeAttempts);
		Assert.Equal(1, allocations[1].DisposeAttempts);
		Assert.Equal(1, allocations[2].DisposeAttempts);
	}

	[Fact]
	public void NetworkInitializationRetryCannotOverwriteRetainedPacketBuffers()
	{
		var fixture = new NetworkFixture();
		fixture.Transport.FailNotifyAtOrAfter = 0;
		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.Initialize());
		var allocations = fixture.Allocator.Allocations;
		var allocationCount = allocations.Count;
		Assert.All(allocations, memory => Assert.False(memory.Disposed));
		fixture.Transport.FailNotifyAtOrAfter = -1;

		var retry = Assert.Throws<InvalidOperationException>(() => fixture.Protocol.Initialize());

		Assert.Contains("cleanup", retry.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(allocationCount, allocations.Count);
		Assert.All(allocations, memory => Assert.False(memory.Disposed));
		Assert.True(fixture.Protocol.TryDispose(out var error), error);
		Assert.All(allocations, memory => Assert.True(memory.Disposed));
	}

	private sealed class NetworkFixture
	{
		public NetworkFixture()
		{
			Transport = new FakeVirtIOProtocolTransport(1, 0, 1);
			Transport.OfferedFeatures[0] = 1u << (int)VirtIONetProtocol.MacFeature;
			Transport.OfferedFeatures[1] = 1;
			Wait = new FakeVirtIOProtocolWait();
			Allocator = new FakeVirtIOMemoryAllocator();
			var device = new VirtIODevice(Transport, Wait, new VirtIONetFeaturePolicy(), 16);
			Protocol = new VirtIONetProtocol(device, Wait, Allocator, new FakeVirtIOMemoryOrdering(), 16);
		}

		public FakeVirtIOProtocolTransport Transport { get; }
		public FakeVirtIOProtocolWait Wait { get; }
		public FakeVirtIOMemoryAllocator Allocator { get; }
		public VirtIONetProtocol Protocol { get; }
	}

	private sealed class GpuFixture
	{
		public GpuFixture()
		{
			Transport = new FakeVirtIOProtocolTransport(16, 0);
			Transport.OfferedFeatures[1] = 1;
			Transport.Configuration[8] = 1;
			Wait = new FakeVirtIOProtocolWait();
			Allocator = new FakeVirtIOMemoryAllocator();
			var device = new VirtIODevice(Transport, Wait, new VirtIOGPUFeaturePolicy(), 16);
			Protocol = new VirtIOGPUProtocol(device, Wait, Allocator, new FakeVirtIOMemoryOrdering(), 16);
		}

		public FakeVirtIOProtocolTransport Transport { get; }
		public FakeVirtIOProtocolWait Wait { get; }
		public FakeVirtIOMemoryAllocator Allocator { get; }
		public VirtIOGPUProtocol Protocol { get; }
	}
}
