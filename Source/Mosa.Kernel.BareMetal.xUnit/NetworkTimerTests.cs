// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

[Collection(NetworkAllocationCollection.Name)]
public class NetworkTimerTests
{
	private sealed class Target : INetworkTimerTarget
	{
		public int Calls;
		public ulong Last;
		public void OnNetworkTimer(ulong nowMilliseconds) { Calls++; Last = nowMilliseconds; }
	}

	private sealed class ReschedulingTarget : INetworkTimerTarget
	{
		public TimerList Timers;
		public Target Other;
		public int Calls;

		public void OnNetworkTimer(ulong nowMilliseconds)
		{
			Calls++;
			if (Calls == 1)
			{
				Timers.Schedule(this, nowMilliseconds, 0);
				Timers.Schedule(Other, nowMilliseconds, 0);
			}
		}
	}

	[Fact]
	public void TimersScheduledDuringCallbackWaitForNextTick()
	{
		var timers = new TimerList(2);
		var second = new Target();
		var first = new ReschedulingTarget { Timers = timers, Other = second };
		Assert.True(timers.Schedule(first, 0, 0));
		timers.Tick(0);
		Assert.Equal(1, first.Calls);
		Assert.Equal(0, second.Calls);
		Assert.Equal(2, timers.Count);
		timers.Tick(0);
		Assert.Equal(2, first.Calls);
		Assert.Equal(1, second.Calls);
		Assert.Equal(0, timers.Count);
	}

	[Fact]
	public void RescheduleCancelCapacityAndWraparound()
	{
		var timers = new TimerList(2);
		var first = new Target();
		var second = new Target();
		var third = new Target();
		Assert.True(timers.Schedule(first, ulong.MaxValue - 5, 10));
		Assert.True(timers.Schedule(second, 0, 100));
		Assert.False(timers.Schedule(third, 0, 1));
		Assert.True(timers.Schedule(second, 0, 20));
		Assert.Equal(2, timers.Count);
		timers.Tick(3);
		Assert.Equal(0, first.Calls);
		timers.Tick(4);
		Assert.Equal(1, first.Calls);
		Assert.Equal(4ul, first.Last);
		Assert.True(timers.Cancel(second));
		Assert.False(timers.Cancel(second));
		Assert.Equal(0, timers.Count);
	}

	[Fact]
	public void SteadyStateSchedulingDoesNotAllocate()
	{
		var timers = new TimerList(1);
		var target = new Target();
		timers.Schedule(target, 0, 1);
		timers.Tick(1);
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 1000; i++)
		{
			timers.Schedule(target, (ulong)i, 1);
			timers.Tick((ulong)i + 1);
		}
		var after = System.GC.GetAllocatedBytesForCurrentThread();
		Assert.Equal(before, after);
		Assert.Equal(1001, target.Calls);
		Assert.Equal(0, timers.Count);
	}
}
