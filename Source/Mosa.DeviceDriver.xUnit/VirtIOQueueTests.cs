// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOQueueTests
{
	[Theory]
	[InlineData(1, 16u, 8u, 24u, 14u, 38u)]
	[InlineData(2, 32u, 10u, 44u, 22u, 66u)]
	[InlineData(8, 128u, 22u, 152u, 70u, 222u)]
	public void LayoutMatchesSplitRingSizes(ushort size, uint descriptor, uint available, uint usedOffset, uint used, uint total)
	{
		Assert.Equal(descriptor, VirtIOQueueLayout.DescriptorSize(size));
		Assert.Equal(available, VirtIOQueueLayout.AvailableSize(size));
		Assert.Equal(usedOffset, VirtIOQueueLayout.UsedOffset(size));
		Assert.Equal(used, VirtIOQueueLayout.UsedSize(size));
		Assert.Equal(total, VirtIOQueueLayout.TotalSize(size));
	}

	[Fact]
	public void FeatureSetUsesBitIndexRatherThanCallerShiftedMask()
	{
		var features = new VirtIOFeatureSet();
		features.Set(35);

		Assert.True(features.IsSet(35));
		Assert.Equal(0u, features.ReadWord(0));
		Assert.Equal(8u, features.ReadWord(1));
	}

	[Fact]
	public void FeatureIntersectionRetainsOnlyOfferedRequestedBits()
	{
		var requested = new VirtIOFeatureSet();
		requested.Set(1);
		requested.Set(35);
		var offered = new VirtIOFeatureSet();
		offered.Set(35);
		var negotiated = new VirtIOFeatureSet();
		negotiated.WriteWord(0, requested.ReadWord(0));
		negotiated.WriteWord(1, requested.ReadWord(1));

		negotiated.Intersect(offered);

		Assert.False(negotiated.IsSet(1));
		Assert.True(negotiated.IsSet(35));
	}

	[Fact]
	public void SubmissionUsesDeviceAddressesAndSynchronizesRings()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FakeVirtIOMemoryOrdering();
		var queue = CreateDisposableQueue(8, allocator, ordering);
		var buffer = new FakeVirtIOMemory(64, 0xABCDEF0000);
		ordering.Operations.Clear();

		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 4, 32, false) }, out var token));

		Assert.NotEqual(0u, token);
		Assert.Equal(0xABCDEF0004ul, allocator.Allocations[0].Read64(0));
		Assert.Equal(1, queue.AvailableIndex);
		Assert.Equal(7, queue.FreeDescriptorCount);
		Assert.Contains($"sync:ToDevice:{allocator.Allocations[0].DeviceAddress}", ordering.Operations);
		Assert.Contains($"sync:ToDevice:{allocator.Allocations[1].DeviceAddress}", ordering.Operations);
		Assert.Contains($"sync:ToDevice:{buffer.DeviceAddress}", ordering.Operations);
		Assert.Contains("release", ordering.Operations);
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void WritablePayloadIsSynchronizedBeforeAvailableIndexPublication()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FakeVirtIOMemoryOrdering();
		var queue = CreateDisposableQueue(8, allocator, ordering);
		var writable = new FakeVirtIOMemory(16, 0x2000);
		allocator.Allocations[1].Write16Observer = (offset, _) =>
		{
			if (offset == 2)
				ordering.Operations.Add("publish");
		};
		ordering.Operations.Clear();

		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(writable, 0, 16, true) }, out _));

		var synchronization = ordering.Operations.IndexOf($"sync:Bidirectional:{writable.DeviceAddress}");
		var publication = ordering.Operations.IndexOf("publish");
		Assert.True(synchronization >= 0);
		Assert.True(publication > synchronization);
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void CompletionValidatesAndSynchronizesBeforeReleasingOwnership()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FakeVirtIOMemoryOrdering();
		var queue = CreateDisposableQueue(8, allocator, ordering);
		var readable = new FakeVirtIOMemory(16, 0x1000);
		var writable = new FakeVirtIOMemory(16, 0x2000);
		Assert.True(queue.TrySubmit(new[]
		{
			new VirtIOQueueBuffer(readable, 0, 16, false),
			new VirtIOQueueBuffer(writable, 0, 16, true)
		}, out var token));
		var head = allocator.Allocations[1].Read16(4);
		var used = allocator.Allocations[2];
		used.Write32(4, head);
		used.Write32(8, 16);
		used.Write16(2, 1);
		ordering.Operations.Clear();

		Assert.True(queue.TryComplete(out var completion));

		Assert.Equal(token, completion.Token);
		Assert.Equal(16u, completion.Length);
		Assert.Equal(8, queue.FreeDescriptorCount);
		Assert.Contains("acquire", ordering.Operations);
		Assert.Contains("sync:FromDevice:8192", ordering.Operations);
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void MultipleSubmissionsCompleteOutOfOrderByDescriptorHead()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var first = new FakeVirtIOMemory(16, 0x1000);
		var second = new FakeVirtIOMemory(16, 0x2000);

		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(first, 0, 16, true) }, out var firstToken));
		var firstHead = allocator.Allocations[1].Read16(4);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(second, 0, 16, true) }, out var secondToken));
		var secondHead = allocator.Allocations[1].Read16(6);
		Assert.Equal(2, queue.OutstandingCount);
		Assert.Equal(6, queue.FreeDescriptorCount);
		var used = allocator.Allocations[2];
		used.Write32(4, secondHead);
		used.Write32(8, 8);
		used.Write32(12, firstHead);
		used.Write32(16, 12);
		used.Write16(2, 2);

		Assert.True(queue.TryComplete(out var completion));
		Assert.Equal(secondToken, completion.Token);
		Assert.Equal(8u, completion.Length);
		Assert.True(queue.TryComplete(out completion));
		Assert.Equal(firstToken, completion.Token);
		Assert.Equal(12u, completion.Length);
		Assert.Equal(0, queue.OutstandingCount);
		Assert.Equal(8, queue.FreeDescriptorCount);
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void CallerOwnedQueueSupportsMultipleOutstandingBuffers()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var template = new VirtIOQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var queue = new VirtIOQueue(8, allocator.Allocations[0], allocator.Allocations[1], allocator.Allocations[2], new FakeVirtIOMemoryOrdering());
		queue.MarkConfigured();
		queue.MarkActive();
		var first = new FakeVirtIOMemory(8, 0x1000);
		var second = new FakeVirtIOMemory(8, 0x2000);

		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(first, 0, 8, true) }, out _));
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(second, 0, 8, true) }, out _));
		Assert.Equal(2, queue.OutstandingCount);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
		template.MarkQuiesced();
		template.Reset();
		template.Dispose();
	}

	[Fact]
	public void DescriptorCapacityStillRejectsExcessSubmissions()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(2, allocator, new FakeVirtIOMemoryOrdering());
		var first = new FakeVirtIOMemory(16, 0x1000);
		var second = new FakeVirtIOMemory(16, 0x2000);
		var third = new FakeVirtIOMemory(16, 0x3000);

		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(first, 0, 16, false) }, out _));
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(second, 0, 16, false) }, out _));
		Assert.False(queue.TrySubmit(new[] { new VirtIOQueueBuffer(third, 0, 16, false) }, out _));
		Assert.Equal(0, queue.FreeDescriptorCount);
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void AvailableAndUsedIndicesWrapWithoutConfusingOutstandingHeads()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(2, allocator, new FakeVirtIOMemoryOrdering());
		var available = allocator.Allocations[1];
		var used = allocator.Allocations[2];
		available.Write16(2, ushort.MaxValue);
		used.Write16(2, ushort.MaxValue);
		typeof(VirtIOQueue).GetField("availableIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(queue, ushort.MaxValue);
		typeof(VirtIOQueue).GetField("lastUsedIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(queue, ushort.MaxValue);
		var first = new FakeVirtIOMemory(8, 0x1000);
		var second = new FakeVirtIOMemory(8, 0x2000);

		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(first, 0, 8, true) }, out var firstToken, out var firstHead));
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(second, 0, 8, true) }, out var secondToken, out var secondHead));
		Assert.Equal(1, queue.AvailableIndex);
		used.Write32(4 + (uint)(ushort.MaxValue % 2) * 8, secondHead);
		used.Write32(8 + (uint)(ushort.MaxValue % 2) * 8, 8);
		used.Write32(4, firstHead);
		used.Write32(8, 8);
		used.Write16(2, 1);

		Assert.True(queue.TryComplete(out var completion));
		Assert.Equal(secondToken, completion.Token);
		Assert.True(queue.TryComplete(out completion));
		Assert.Equal(firstToken, completion.Token);
		Assert.Equal(1, queue.LastUsedIndex);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void PrePublicationFailureRestoresExactDescriptorOrder()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var template = new VirtIOQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var available = new FaultInjectingVirtIOMemory(allocator.Allocations[1]);
		var queue = new VirtIOQueue(8, allocator.Allocations[0], available, allocator.Allocations[2], new FakeVirtIOMemoryOrdering());
		queue.MarkConfigured();
		queue.MarkActive();
		var first = new FakeVirtIOMemory(8, 0x1000);
		var second = new FakeVirtIOMemory(8, 0x2000);
		available.ThrowBeforeWriteOffset = 4;

		Assert.Throws<InvalidOperationException>(() => queue.TrySubmit(new[] { new VirtIOQueueBuffer(first, 0, 8, true) }, out _));

		Assert.Equal(8, queue.FreeDescriptorCount);
		Assert.Equal(0, queue.AvailableIndex);
		var freeDescriptors = (ushort[])typeof(VirtIOQueue).GetField("freeDescriptors", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(queue);
		for (var index = 0; index < freeDescriptors.Length; index++)
			Assert.Equal((ushort)(7 - index), freeDescriptors[index]);
		available.ThrowBeforeWriteOffset = uint.MaxValue;
		queue.MarkQuiesced();
		queue.Reset();
		queue.MarkConfigured();
		queue.MarkActive();
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(second, 0, 8, true) }, out _, out var head));
		Assert.Equal(0, head);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
		template.MarkQuiesced();
		template.Reset();
		template.Dispose();
	}

	[Fact]
	public void BlockSizedRequestIsNotRejectedByIncorrectSmallLimit()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var buffer = new FakeVirtIOMemory(512, 0x1000);

		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 512, true) }, out _));
		Assert.Equal(512u, allocator.Allocations[0].Read32(8));
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void TotalDescriptorLengthOverflowIsRejected()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var first = new FakeVirtIOMemory(uint.MaxValue, 0x1000, allocateStorage: false);
		var second = new FakeVirtIOMemory(2, 0x100000000, allocateStorage: false);

		Assert.Throws<ArgumentException>(() => queue.TrySubmit(new[]
		{
			new VirtIOQueueBuffer(first, 0, uint.MaxValue, false),
			new VirtIOQueueBuffer(second, 0, 2, false)
		}, out _));
		Assert.Equal(8, queue.FreeDescriptorCount);
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void EventIndexSuppressionAndEnablementUseOppositeEventEntries()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FakeVirtIOMemoryOrdering();
		var queue = new VirtIOQueue(8, allocator, ordering);
		queue.SetEventIndexEnabled(true);
		queue.MarkConfigured();
		queue.MarkActive();
		ordering.Operations.Clear();

		queue.SuppressInterrupts();

		Assert.Equal(0, allocator.Allocations[1].Read16(0));
		Assert.Equal(ushort.MaxValue, allocator.Allocations[1].Read16(VirtIOQueueLayout.AvailableEventOffset(8)));
		Assert.Contains("release", ordering.Operations);
		queue.EnableInterrupts();
		Assert.Equal(0, allocator.Allocations[1].Read16(VirtIOQueueLayout.AvailableEventOffset(8)));
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void LegacyInterruptSuppressionUsesAvailableFlags()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		queue.SuppressInterrupts();
		Assert.Equal(1, allocator.Allocations[1].Read16(0));
		queue.EnableInterrupts();
		Assert.Equal(0, allocator.Allocations[1].Read16(0));
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void ReadableDescriptorCannotFollowWritableDescriptor()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var buffer = new FakeVirtIOMemory(16, 0x1000);

		Assert.Throws<ArgumentException>(() => queue.TrySubmit(new[]
		{
			new VirtIOQueueBuffer(buffer, 0, 16, true),
			new VirtIOQueueBuffer(buffer, 0, 16, false)
		}, out _));
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void NonHeadCompletionIsRejectedWithoutReleasingDescriptors()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		Assert.True(queue.TrySubmit(new[]
		{
			new VirtIOQueueBuffer(buffer, 0, 16, false),
			new VirtIOQueueBuffer(buffer, 0, 16, true)
		}, out _));
		var head = allocator.Allocations[1].Read16(4);
		var used = allocator.Allocations[2];
		used.Write32(4, (uint)(head + 1));
		used.Write16(2, 1);

		Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));
		Assert.Equal(6, queue.FreeDescriptorCount);
		Assert.True(queue.IsFailed);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void ExcessiveCompletionAdvanceIsRejectedWithoutReleasingDescriptors()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, true) }, out _));
		var used = allocator.Allocations[2];
		used.Write16(2, 2);

		Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));
		Assert.Equal(7, queue.FreeDescriptorCount);
		Assert.Equal(0, queue.LastUsedIndex);
		Assert.True(queue.IsFailed);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void ExcessiveUsedLengthIsRejected()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, true) }, out _));
		var head = allocator.Allocations[1].Read16(4);
		var used = allocator.Allocations[2];
		used.Write32(4, head);
		used.Write32(8, 17);
		used.Write16(2, 1);

		Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));
		Assert.Equal(7, queue.FreeDescriptorCount);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void CallerArrayMutationDoesNotChangeCompletionMetadata()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FakeVirtIOMemoryOrdering();
		var queue = CreateDisposableQueue(8, allocator, ordering);
		var first = new FakeVirtIOMemory(16, 0x1000);
		var second = new FakeVirtIOMemory(16, 0x2000);
		var buffers = new[] { new VirtIOQueueBuffer(first, 0, 16, true) };
		Assert.True(queue.TrySubmit(buffers, out _));
		buffers[0] = new VirtIOQueueBuffer(second, 0, 16, true);
		var head = allocator.Allocations[1].Read16(4);
		var used = allocator.Allocations[2];
		used.Write32(4, head);
		used.Write16(2, 1);
		ordering.Operations.Clear();

		Assert.True(queue.TryComplete(out _));
		Assert.Contains("sync:FromDevice:4096", ordering.Operations);
		Assert.DoesNotContain("sync:FromDevice:8192", ordering.Operations);
		queue.MarkQuiesced();
		queue.MarkConfigured();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void DisposeWaitsForResetBeforeReclaimingMemory()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = new VirtIOQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		queue.MarkConfigured();
		queue.MarkActive();
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, out _));

		queue.Dispose();
		queue.Dispose();
		Assert.All(allocator.Allocations, memory => Assert.False(memory.Disposed));
		queue.MarkQuiesced();
		Assert.All(allocator.Allocations, memory => Assert.False(memory.Disposed));
		queue.Reset();

		Assert.All(allocator.Allocations, memory => Assert.True(memory.Disposed));
		Assert.Throws<ObjectDisposedException>(() => queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, out _));
	}

	[Fact]
	public void PostPublicationFailureQuarantinesWithoutRollingBackDescriptors()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FakeVirtIOMemoryOrdering();
		var queue = new VirtIOQueue(8, allocator, ordering);
		queue.MarkConfigured();
		queue.MarkActive();
		var available = new FaultInjectingVirtIOMemory(allocator.Allocations[1]);
		var exposedQueue = new VirtIOQueue(8, allocator.Allocations[0], available, allocator.Allocations[2], ordering);
		exposedQueue.MarkConfigured();
		exposedQueue.MarkActive();
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		available.ThrowAfterWriteOffset = 2;

		Assert.Throws<InvalidOperationException>(() => exposedQueue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, out _));

		Assert.True(exposedQueue.IsFailed);
		Assert.Equal(7, exposedQueue.FreeDescriptorCount);
		Assert.Throws<InvalidOperationException>(() => exposedQueue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, out _));
		exposedQueue.MarkQuiesced();
		exposedQueue.Reset();
		exposedQueue.Dispose();
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void CompletionFailureBeforeCommitDoesNotReleaseDescriptors()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FaultInjectingOrdering();
		var queue = new VirtIOQueue(8, allocator, ordering);
		queue.SetEventIndexEnabled(true);
		queue.MarkConfigured();
		queue.MarkActive();
		queue.EnableInterrupts();
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, true) }, out _));
		var head = allocator.Allocations[1].Read16(4);
		var used = allocator.Allocations[2];
		used.Write32(4, head);
		used.Write32(8, 16);
		used.Write16(2, 1);
		ordering.ThrowOnRelease = true;

		Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));

		Assert.True(queue.IsFailed);
		Assert.Equal(7, queue.FreeDescriptorCount);
		Assert.Equal(0, queue.LastUsedIndex);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Theory]
	[InlineData(16, 2u)]
	[InlineData(32, 4u)]
	[InlineData(32, 8u)]
	public void CompletionReadFailuresQuarantineWithoutReleasingDescriptors(int width, uint offset)
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateQueueWithPendingCompletion(allocator, new FakeVirtIOMemoryOrdering(), out var used);
		if (width == 16)
			used.ThrowOnRead16Offset = offset;
		else
			used.ThrowOnRead32Offset = offset;

		Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));

		AssertSingleCompletionQuarantined(queue);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void CompletionAcquireFailureQuarantinesWithoutReleasingDescriptors()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FaultInjectingOrdering();
		var queue = CreateQueueWithPendingCompletion(allocator, ordering, out _);
		ordering.ThrowOnAcquire = true;

		Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));

		AssertSingleCompletionQuarantined(queue);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void CompletionSynchronizeFailuresQuarantineWithoutReleasingDescriptors(int call)
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var ordering = new FaultInjectingOrdering();
		var queue = CreateQueueWithPendingCompletion(allocator, ordering, out _);
		ordering.ThrowOnSynchronizeCall = call;

		Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));

		AssertSingleCompletionQuarantined(queue);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void DistinctHeadsInOneObservedBatchCompleteNormally()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(2, allocator, new FakeVirtIOMemoryOrdering());
		var first = new FakeVirtIOMemory(16, 0x1000);
		var second = new FakeVirtIOMemory(16, 0x2000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(first, 0, 16, true) }, out var firstToken, out var firstHead));
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(second, 0, 16, true) }, out var secondToken, out var secondHead));
		var used = allocator.Allocations[2];
		used.Write32(4, firstHead);
		used.Write32(8, 8);
		used.Write32(12, secondHead);
		used.Write32(16, 12);
		used.Write16(2, 2);

		Assert.True(queue.TryComplete(out var completion));
		Assert.Equal(firstToken, completion.Token);
		Assert.True(queue.TryComplete(out completion));
		Assert.Equal(secondToken, completion.Token);
		Assert.Equal(0, queue.OutstandingCount);
		Assert.Equal(2, queue.FreeDescriptorCount);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void DuplicateHeadCannotCompleteReusedDescriptorFromSameUsedBatch()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(2, allocator, new FakeVirtIOMemoryOrdering());
		var first = new FakeVirtIOMemory(16, 0x1000);
		var second = new FakeVirtIOMemory(16, 0x2000);
		var replacement = new FakeVirtIOMemory(16, 0x3000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(first, 0, 16, true) }, out var firstToken, out var firstHead));
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(second, 0, 16, true) }, out _, out var secondHead));
		Assert.NotEqual(firstHead, secondHead);
		var used = allocator.Allocations[2];
		used.Write32(4, firstHead);
		used.Write32(8, 8);
		used.Write32(12, firstHead);
		used.Write32(16, 8);
		used.Write16(2, 2);

		Assert.True(queue.TryComplete(out var completion));
		Assert.Equal(firstToken, completion.Token);
		Assert.Equal((ushort)1, queue.LastUsedIndex);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(replacement, 0, 16, true) }, out var replacementToken, out var replacementHead));
		Assert.Equal(firstHead, replacementHead);
		Assert.NotEqual(firstToken, replacementToken);

		var error = Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));
		Assert.Contains("duplicate", error.Message, StringComparison.OrdinalIgnoreCase);

		Assert.True(queue.IsFailed);
		Assert.Equal(2, queue.OutstandingCount);
		Assert.Equal(0, queue.FreeDescriptorCount);
		Assert.Equal((ushort)1, queue.LastUsedIndex);
		AssertResetRequired(queue);
		queue.MarkQuiesced();
		queue.Reset();
		queue.Dispose();
	}

	[Fact]
	public void DescriptorBufferEndpointOverflowIsRejectedWithoutUnderflow()
	{
		var memory = new FakeVirtIOMemory(2, ulong.MaxValue, allocateStorage: false);
		Assert.Throws<ArgumentOutOfRangeException>(() => new VirtIOQueueBuffer(memory, 1, 0, false));
		var valid = new FakeVirtIOMemory(1, ulong.MaxValue, allocateStorage: false);
		Assert.Equal(ulong.MaxValue, new VirtIOQueueBuffer(valid, 0, 1, false).Memory.DeviceAddress);
	}

	[Fact]
	public void QueueRegionAddressOverflowIsRejectedAndAllocationsAreReleased()
	{
		var allocator = new OverflowingAllocator();

		Assert.Throws<ArgumentOutOfRangeException>(() => new VirtIOQueue(8, allocator, new FakeVirtIOMemoryOrdering()));

		Assert.Equal(3, allocator.Allocations.Count);
		Assert.All(allocator.Allocations, allocation => Assert.True(allocation.Disposed));
	}

	[Fact]
	public void DisposeRequestImmediatelyRejectsNewSubmissions()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = CreateDisposableQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, out _));
		queue.Dispose();

		Assert.Throws<ObjectDisposedException>(() => queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, false) }, out _));
		queue.MarkQuiesced();
		queue.Reset();
	}

	[Fact]
	public void PartialDisposalAttemptsEveryRegionAndCanBeRetried()
	{
		var allocator = new FakeVirtIOMemoryAllocator();
		var queue = new VirtIOQueue(8, allocator, new FakeVirtIOMemoryOrdering());
		queue.MarkConfigured();
		allocator.Allocations[0].ThrowOnceOnDispose = true;
		queue.MarkQuiesced();
		queue.Dispose();

		Assert.Throws<InvalidOperationException>(() => queue.Reset());

		Assert.False(queue.IsDisposed);
		Assert.Equal(1, allocator.Allocations[0].DisposeAttempts);
		Assert.Equal(1, allocator.Allocations[1].DisposeAttempts);
		Assert.Equal(1, allocator.Allocations[2].DisposeAttempts);
		Assert.True(allocator.Allocations[1].Disposed);
		Assert.True(allocator.Allocations[2].Disposed);
		queue.Dispose();
		Assert.True(queue.IsDisposed);
		Assert.Equal(2, allocator.Allocations[0].DisposeAttempts);
		Assert.Equal(1, allocator.Allocations[1].DisposeAttempts);
		Assert.Equal(1, allocator.Allocations[2].DisposeAttempts);
		queue.Dispose();
		Assert.Equal(2, allocator.Allocations[0].DisposeAttempts);
		Assert.Equal(1, allocator.Allocations[1].DisposeAttempts);
		Assert.Equal(1, allocator.Allocations[2].DisposeAttempts);
	}

	private static VirtIOQueue CreateQueueWithPendingCompletion(FakeVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, out FakeVirtIOMemory used)
	{
		var queue = CreateDisposableQueue(8, allocator, ordering);
		var buffer = new FakeVirtIOMemory(16, 0x1000);
		Assert.True(queue.TrySubmit(new[] { new VirtIOQueueBuffer(buffer, 0, 16, true) }, out _));
		var head = allocator.Allocations[1].Read16(4);
		used = allocator.Allocations[2];
		used.Write32(4, head);
		used.Write32(8, 16);
		used.Write16(2, 1);
		return queue;
	}

	private static void AssertSingleCompletionQuarantined(VirtIOQueue queue)
	{
		Assert.True(queue.IsFailed);
		AssertResetRequired(queue);
		Assert.Equal(1, queue.OutstandingCount);
		Assert.Equal(7, queue.FreeDescriptorCount);
		Assert.Equal((ushort)0, queue.LastUsedIndex);
	}

	private static void AssertResetRequired(VirtIOQueue queue)
	{
		var error = Assert.Throws<InvalidOperationException>(() => queue.TryComplete(out _));
		Assert.Contains("reset", error.Message, StringComparison.OrdinalIgnoreCase);
	}

	private static VirtIOQueue CreateDisposableQueue(ushort size, FakeVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering)
	{
		var queue = new VirtIOQueue(size, allocator, ordering);
		queue.MarkConfigured();
		queue.MarkActive();
		return queue;
	}

	private sealed class OverflowingAllocator : IVirtIOMemoryAllocator
	{
		public List<FakeVirtIOMemory> Allocations { get; } = new List<FakeVirtIOMemory>();

		public IVirtIOMemory Allocate(uint size, uint alignment)
		{
			var address = Allocations.Count == 0 ? ulong.MaxValue - 15 : 0x100000000ul + (ulong)Allocations.Count * 0x10000;
			var memory = new FakeVirtIOMemory(size, address, alignment);
			Allocations.Add(memory);
			return memory;
		}
	}

	private sealed class FaultInjectingOrdering : IVirtIOMemoryOrdering
	{
		private int throwOnSynchronizeCall = -1;
		private int synchronizeCallCount;

		public bool ThrowOnRelease { get; set; }

		public bool ThrowOnAcquire { get; set; }

		public int ThrowOnSynchronizeCall
		{
			set
			{
				throwOnSynchronizeCall = value;
				synchronizeCallCount = 0;
			}
		}

		public void Release()
		{
			if (!ThrowOnRelease)
				return;
			ThrowOnRelease = false;
			throw new InvalidOperationException("Injected release failure");
		}

		public void Acquire()
		{
			if (!ThrowOnAcquire)
				return;
			ThrowOnAcquire = false;
			throw new InvalidOperationException("Injected acquire failure");
		}

		public void Synchronize(IVirtIOMemory memory, VirtIODmaDirection direction)
		{
			if (throwOnSynchronizeCall < 0 || synchronizeCallCount++ != throwOnSynchronizeCall)
				return;
			throwOnSynchronizeCall = -1;
			throw new InvalidOperationException("Injected synchronization failure");
		}
	}
}
