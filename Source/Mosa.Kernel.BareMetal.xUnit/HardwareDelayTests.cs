// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class HardwareDelayTests
{
	[Fact]
	public void WaitRoundsUpAndIncludesCounterPhase()
	{
		var counter = new FakeCounter { Frequency = 3579545, Mask = 0xFFFFFF, Step = 1 };
		Assert.True(HardwareDelay.Wait(counter, 1, 5));
		Assert.Equal(6u, counter.ReadCount);
	}

	[Fact]
	public void WaitHandlesCounterWrap()
	{
		var counter = new FakeCounter { Frequency = 1000000, Mask = 0xFF, Value = 254, Step = 1 };
		Assert.True(HardwareDelay.Wait(counter, 2, 3));
		Assert.Equal(2u, counter.Value);
	}

	[Fact]
	public void StalledCounterFailsWithinPollLimit()
	{
		var counter = new FakeCounter { Frequency = 1000000, Mask = 0xFFFFFF };
		Assert.False(HardwareDelay.Wait(counter, 2, 7));
		Assert.Equal(8u, counter.ReadCount);
	}

	[Fact]
	public void InvalidOrUnavailableCounterIsNotRead()
	{
		var counter = new FakeCounter { Frequency = 0, Mask = 0xFFFFFF };
		Assert.False(HardwareDelay.Wait(counter, 1));
		counter.Frequency = 1000000;
		counter.Mask = 0xFE;
		Assert.False(HardwareDelay.Wait(counter, 1));
		counter.Mask = 0xFF;
		Assert.False(HardwareDelay.Wait(counter, 127));
		Assert.Equal(0u, counter.ReadCount);
		Assert.True(HardwareDelay.Wait(counter, 0));
	}

	private sealed class FakeCounter : IHardwareDelayCounter
	{
		public uint Frequency { get; set; }
		public uint Mask { get; set; }
		public uint Value;
		public uint Step;
		public uint ReadCount;

		public uint Read()
		{
			ReadCount++;
			var result = Value;
			Value = (Value + Step) & Mask;
			return result;
		}
	}
}
