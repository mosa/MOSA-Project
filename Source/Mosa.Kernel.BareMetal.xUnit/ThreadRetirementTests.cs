// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Xunit;
using KernelThread = Mosa.Kernel.BareMetal.Thread;
using ThreadStatus = System.Threading.ThreadStatus;

namespace Mosa.Kernel.BareMetal.xUnit;

public class ThreadRetirementTests
{
	[Fact]
	public void DifferentActiveStackMarksTerminated()
	{
		var retiring = MakeThread(1, 0x1000, 0x2000, ThreadStatus.Terminating);
		var current = MakeThread(2, 0x2000, 0x3000, ThreadStatus.Running);

		Assert.True(ThreadRetirement.TryMarkTerminated(retiring, current, new Pointer(0x2FFFu)));
		Assert.Equal(ThreadStatus.Terminated, retiring.Status);
	}

	[Theory]
	[InlineData(0x1000u)]
	[InlineData(0x1FFFu)]
	[InlineData(0x3000u)]
	[InlineData(0u)]
	public void FrameOutsideSuccessorStackDoesNotRetire(uint frame)
	{
		var retiring = MakeThread(1, 0x1000, 0x2000, ThreadStatus.Terminating);
		var current = MakeThread(2, 0x2000, 0x3000, ThreadStatus.Running);

		Assert.False(ThreadRetirement.TryMarkTerminated(retiring, current, new Pointer(frame)));
		Assert.Equal(ThreadStatus.Terminating, retiring.Status);
	}

	[Fact]
	public void SameOrOverlappingStacksCannotProveRetirement()
	{
		var retiring = MakeThread(1, 0x1000, 0x3000, ThreadStatus.Terminating);
		var current = MakeThread(2, 0x2000, 0x4000, ThreadStatus.Running);

		Assert.False(ThreadRetirement.TryMarkTerminated(retiring, retiring, new Pointer(0x2000u)));
		Assert.False(ThreadRetirement.TryMarkTerminated(retiring, current, new Pointer(0x3800u)));
		Assert.Equal(ThreadStatus.Terminating, retiring.Status);
	}

	[Fact]
	public void OnlyTerminatingThreadCanBeRetired()
	{
		var retiring = MakeThread(1, 0x1000, 0x2000, ThreadStatus.Running);
		var current = MakeThread(2, 0x2000, 0x3000, ThreadStatus.Running);

		Assert.False(ThreadRetirement.TryMarkTerminated(retiring, current, new Pointer(0x2000u)));
		Assert.Equal(ThreadStatus.Running, retiring.Status);
	}

	[Fact]
	public void RecycleReplacesIdentityWithoutChangingRetiredThread()
	{
		var retired = MakeThread(1, 0x1000, 0x2000, ThreadStatus.Terminated);
		retired.SlotKind = KernelThread.RecyclableSlot;
		retired.ID = 42;
		var threads = new[] { new KernelThread(0), retired };

		Assert.True(ThreadRetirement.TryRecycle(threads, 1, retired));
		Assert.NotSame(retired, threads[1]);
		Assert.Equal(ThreadStatus.Empty, threads[1].Status);
		Assert.Equal(KernelThread.RecyclableSlot, threads[1].SlotKind);
		Assert.Equal(0, threads[1].CreationClaim);
		Assert.Equal(retired.StackBottom, threads[1].RecycledStackBottom);
		Assert.Equal(retired.StackTop, threads[1].RecycledStackTop);
		Assert.Equal(42u, retired.ID);
		Assert.Equal(new Pointer(0x1000u), retired.StackBottom);
		Assert.False(ThreadRetirement.TryRecycle(threads, 1, retired));
	}

	[Fact]
	public void RecycleRejectsIneligibleThreads()
	{
		var retired = MakeThread(1, 0x1000, 0x2000, ThreadStatus.Terminated);
		var threads = new[] { new KernelThread(0), retired };
		Assert.False(ThreadRetirement.TryRecycle(threads, 1, retired));
		retired.SlotKind = KernelThread.RecyclableSlot;
		Assert.False(ThreadRetirement.TryRecycle(threads, 2, retired));
		retired.RetirementVerified = 0;
		Assert.False(ThreadRetirement.TryRecycle(threads, 1, retired));
		retired.RetirementVerified = 1;
		retired.Status = ThreadStatus.Terminating;
		Assert.False(ThreadRetirement.TryRecycle(threads, 1, retired));
		retired.Status = ThreadStatus.Terminated;
		retired.ownedMonitorCount = 1;
		Assert.False(ThreadRetirement.TryRecycle(threads, 1, retired));
		retired.ownedMonitorCount = 0;
		retired.ActiveSystemCall = new SystemCallRequest(retired);
		Assert.False(ThreadRetirement.TryRecycle(threads, 1, retired));
		retired.ActiveSystemCall = null;
		retired.GCParked = 1;
		Assert.False(ThreadRetirement.TryRecycle(threads, 1, retired));
		Assert.Same(retired, threads[1]);
	}

	[Fact]
	public void ConcurrentRecycleHasExactlyOneWinner()
	{
		for (var round = 0; round < 100; round++)
		{
			var retired = MakeThread(1, 0x1000, 0x2000, ThreadStatus.Terminated);
			retired.SlotKind = KernelThread.RecyclableSlot;
			var threads = new[] { new KernelThread(0), retired };
			var successes = 0;
			Parallel.For(0, 16, _ =>
			{
				if (ThreadRetirement.TryRecycle(threads, 1, retired))
					Interlocked.Increment(ref successes);
			});
			Assert.Equal(1, successes);
		}
	}

	private static KernelThread MakeThread(uint index, uint bottom, uint top, ThreadStatus status) => new(index)
	{
		StackBottom = new Pointer(bottom),
		StackTop = new Pointer(top),
		Status = status,
		RetirementVerified = status == ThreadStatus.Terminated ? 1 : 0
	};
}
