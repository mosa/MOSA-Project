// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

[Collection(NetworkAllocationCollection.Name)]
public class PacketPoolTests
{
	[Fact]
	public void ExhaustionAndReturnMaintainCounters()
	{
		var pool = new PacketPool(2);
		var first = pool.Rent();
		var second = pool.Rent();
		Assert.Null(pool.Rent());
		Assert.Equal(0, pool.FreeCount);
		Assert.Equal(2, pool.InUseCount);
		Assert.Equal(2, pool.HighWaterMark);
		Assert.Equal(1ul, pool.ExhaustionCount);
		Assert.True(pool.Return(first));
		Assert.False(pool.Return(first));
		Assert.False(new PacketPool(1).Return(second));
		Assert.True(pool.Return(second));
		Assert.Equal(2, pool.FreeCount);
		Assert.Equal(0, pool.InUseCount);
	}

	[Fact]
	public void PacketBoundsAndHeadroomResetOnReuse()
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(PacketPool.BufferSize - PacketPool.DefaultHeadroom));
		Assert.False(packet.TryAppend(1));
		Assert.False(packet.TryPrepend(PacketPool.DefaultHeadroom + 1));
		Assert.True(packet.TryPrepend(PacketPool.DefaultHeadroom));
		Assert.Equal(0, packet.Offset);
		Assert.Equal(PacketPool.BufferSize, packet.Length);
		Assert.False(packet.TryRemovePrefix(PacketPool.BufferSize + 1));
		Assert.True(packet.TryRemovePrefix(14));
		Assert.True(pool.Return(packet));
		Assert.False(packet.TryAppend(0));
		Assert.Same(packet, pool.Rent());
		Assert.Equal(PacketPool.DefaultHeadroom, packet.Offset);
		Assert.Equal(0, packet.Length);
		Assert.False(packet.TryAppend(-1));
		Assert.False(packet.TryPrepend(-1));
		Assert.False(packet.TryRemovePrefix(-1));
	}

	[Fact]
	public void RentAndReturnDoNotAllocateAfterInitialization()
	{
		var pool = new PacketPool(1);
		var warmup = pool.Rent();
		pool.Return(warmup);
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 10000; i++)
		{
			var packet = pool.Rent();
			packet.TryAppend(64);
			packet.TryPrepend(42);
			pool.Return(packet);
		}
		var after = System.GC.GetAllocatedBytesForCurrentThread();
		Assert.Equal(before, after);
		Assert.Equal(1, pool.FreeCount);
	}
}
