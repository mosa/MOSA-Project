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

	private static KernelThread MakeThread(uint index, uint bottom, uint top, ThreadStatus status) => new(index)
	{
		StackBottom = new Pointer(bottom),
		StackTop = new Pointer(top),
		Status = status
	};
}
