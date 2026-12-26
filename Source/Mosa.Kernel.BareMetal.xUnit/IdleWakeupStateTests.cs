// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class IdleWakeupStateTests
{
	[Fact]
	public void ClaimIsCoalescedUntilTheInterruptCompletes()
	{
		var state = 0;
		Assert.False(IdleWakeupState.TryClaim(ref state));
		IdleWakeupState.Publish(ref state);
		Assert.True(IdleWakeupState.IsIdle(ref state));
		Assert.True(IdleWakeupState.TryClaim(ref state));
		Assert.False(IdleWakeupState.TryClaim(ref state));
		IdleWakeupState.Publish(ref state);
		Assert.False(IdleWakeupState.TryLeave(ref state));
		Assert.True(IdleWakeupState.Complete(ref state));
		Assert.False(IdleWakeupState.IsIdle(ref state));
		Assert.False(IdleWakeupState.Complete(ref state));
	}

	[Fact]
	public void LeavingIdlePreventsAStaleWakeupClaim()
	{
		var state = 0;
		IdleWakeupState.Publish(ref state);
		Assert.True(IdleWakeupState.TryLeave(ref state));
		Assert.False(IdleWakeupState.TryClaim(ref state));
		Assert.True(IdleWakeupState.TryLeave(ref state));
	}

	[Fact]
	public void ConcurrentClaimAndDispatchCannotBothWin()
	{
		for (var iteration = 0; iteration < 1000; iteration++)
		{
			var state = 0;
			var claimed = false;
			var left = false;
			IdleWakeupState.Publish(ref state);
			Parallel.Invoke(() => claimed = IdleWakeupState.TryClaim(ref state),
				() => left = IdleWakeupState.TryLeave(ref state));
			Assert.NotEqual(claimed, left);
			if (claimed)
				Assert.True(IdleWakeupState.Complete(ref state));
		}
	}
}
