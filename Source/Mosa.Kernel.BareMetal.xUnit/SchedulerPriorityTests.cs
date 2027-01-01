// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Kernel.BareMetal;
using Xunit;
using KernelThread = Mosa.Kernel.BareMetal.Thread;
using ThreadStatus = System.Threading.ThreadStatus;

namespace Mosa.Kernel.BareMetal.xUnit;

public class SchedulerPriorityTests
{
	[Theory]
	[InlineData(SchedulerPriority.Low, 3, "Low")]
	[InlineData(SchedulerPriority.Medium, 5, "Med")]
	[InlineData(SchedulerPriority.High, 7, "High")]
	public void PriorityMapsToQuantumAndSnapshot(SchedulerPriority priority, int quantum, string label)
	{
		var thread = new KernelThread(1);
		Assert.Equal(SchedulerPriority.Medium, thread.Priority);
		Assert.Equal(5, thread.PriorityValue);
		thread.Priority = priority;
		var snapshot = new ThreadSnapshot(thread, ThreadStatus.Running);
		Assert.Equal(quantum, thread.PriorityValue);
		Assert.Equal(priority, snapshot.Priority);
		Assert.Equal(label, TaskMonitorApp.PriorityName(snapshot.Priority));
		thread.Priority = SchedulerPriority.Medium;
		Assert.Equal(priority, snapshot.Priority);
	}

	[Fact]
	public void ParallelWorkCarriesTheRequestedPriority()
	{
		var normal = new ParallelForWork(0, 0, _ => { });
		var low = new ParallelForWork(0, 0, _ => { }, SchedulerPriority.Low);
		Assert.Equal(SchedulerPriority.Medium, normal.Priority);
		Assert.Equal(SchedulerPriority.Low, low.Priority);
	}

	[Fact]
	public void ParallelWorkerNamesIdentifyAssignedJobAndInstance()
	{
		var wallpaper = new ParallelForWork(0, 0, _ => { }, SchedulerPriority.Low, "Wallpaper");
		var other = new ParallelForWork(0, 0, _ => { });
		Assert.Equal("Wallpaper 1", wallpaper.GetWorkerName(1));
		Assert.Equal("Wallpaper 4", wallpaper.GetWorkerName(4));
		Assert.Equal("Parallel worker", other.GetWorkerName(1));
	}

	[Fact]
	public void InvalidPriorityIsRejectedWithoutChangingTheThread()
	{
		var thread = new KernelThread(1);
		Assert.Throws<ArgumentOutOfRangeException>(() => thread.Priority = (SchedulerPriority)100);
		Assert.Equal(SchedulerPriority.Medium, thread.Priority);
	}

	[Fact]
	public void RunnablePrioritiesReceiveBoundedWeightedTurnsWithoutStarvation()
	{
		var threads = new[] { new KernelThread(0), new KernelThread(1), new KernelThread(2), new KernelThread(3) };
		threads[1].Priority = SchedulerPriority.High;
		threads[2].Priority = SchedulerPriority.Medium;
		threads[3].Priority = SchedulerPriority.Low;
		for (var index = 1; index < threads.Length; index++)
		{
			threads[index].ProcessorIndex = 0;
			threads[index].Status = ThreadStatus.Running;
		}
		var current = SchedulerDispatch.Select(threads, null, 1, 0, threads[0]);
		var counts = new int[4];
		for (var tick = 0; tick < 150; tick++)
		{
			counts[current.Index]++;
			current = SchedulerDispatch.Select(threads, current, 1, 0, threads[0], true);
		}
		Assert.Equal(70, counts[1]);
		Assert.Equal(50, counts[2]);
		Assert.Equal(30, counts[3]);
	}

	[Fact]
	public void LowPriorityRunsEvenWithManyHighPriorityCompetitors()
	{
		var threads = new KernelThread[102];
		for (var index = 0; index < threads.Length; index++)
		{
			threads[index] = new KernelThread((uint)index) { ProcessorIndex = 0 };
			if (index != 0)
			{
				threads[index].Status = ThreadStatus.Running;
				threads[index].Priority = index == 101 ? SchedulerPriority.Low : SchedulerPriority.High;
			}
		}
		var current = SchedulerDispatch.Select(threads, null, 1, 0, threads[0]);
		for (var tick = 0; tick < 700; tick++)
			current = SchedulerDispatch.Select(threads, current, 1, 0, threads[0], true);
		Assert.Same(threads[101], current);
		Assert.Equal(3, current.RemainingQuantum);
	}

	[Fact]
	public void TimerContinuationNeverRunsAThreadOwnedByAnotherProcessor()
	{
		var threads = new[] { new KernelThread(0), new KernelThread(1), new KernelThread(2) };
		threads[2].ProcessorIndex = 0;
		threads[2].Status = ThreadStatus.Running;
		threads[2].RemainingQuantum = 7;
		Assert.Same(threads[1], SchedulerDispatch.Select(threads, threads[2], 2, 1, threads[1], true));
	}

	[Fact]
	public void YieldSleepAndPriorityChangesTakeEffectAtQuantumBoundaries()
	{
		var threads = new[] { new KernelThread(0), new KernelThread(1), new KernelThread(2) };
		threads[1].ProcessorIndex = 0;
		threads[2].ProcessorIndex = 0;
		threads[1].Status = ThreadStatus.Running;
		threads[2].Status = ThreadStatus.Running;
		threads[1].Priority = SchedulerPriority.High;
		var current = SchedulerDispatch.Select(threads, null, 1, 0, threads[0]);
		current.Priority = SchedulerPriority.Low;
		Assert.Same(threads[1], SchedulerDispatch.Select(threads, current, 1, 0, threads[0], true));
		Assert.Same(threads[2], SchedulerDispatch.Select(threads, current, 1, 0, threads[0]));
		current.IdleWait = 1;
		Assert.Same(threads[2], SchedulerDispatch.Select(threads, current, 1, 0, threads[0], true));
		current.IdleWait = 0;
		threads[2].Status = ThreadStatus.Sleeping;
		current = SchedulerDispatch.Select(threads, threads[2], 1, 0, threads[0], true);
		Assert.Same(threads[1], current);
		Assert.Equal(3, current.RemainingQuantum);
		threads[1].Status = ThreadStatus.Sleeping;
		Assert.Same(threads[0], SchedulerDispatch.Select(threads, current, 1, 0, threads[0], true));
	}
}
