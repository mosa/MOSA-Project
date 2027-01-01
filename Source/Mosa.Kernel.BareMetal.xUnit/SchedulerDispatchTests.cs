// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Xunit;
using KernelThread = Mosa.Kernel.BareMetal.Thread;

namespace Mosa.Runtime
{
	[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Class | AttributeTargets.Struct)]
	internal sealed class NoSafePointAttribute : Attribute;
}

namespace System.Threading
{
	public enum ThreadStatus { Empty, Running, Terminating, Terminated, Sleeping }
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class SchedulerDispatchTests
	{
		private static KernelThread[] CreateThreads(int count)
		{
			return Enumerable.Range(0, count).Select(index => new KernelThread((uint)index)).ToArray();
		}

		[Fact]
		public void LeastLoadedPlacementReservesLoadsAndBspLosesTies()
		{
			var runnableCounts = new int[4];
			var processors = Enumerable.Range(0, 9)
				.Select(_ => SchedulerDispatch.SelectLeastLoadedAndReserve(runnableCounts))
				.ToArray();

			Assert.Equal(new[] { 1, 2, 3, 0, 1, 2, 3, 0, 1 }, processors);
			Assert.Equal(new[] { 2, 3, 2, 2 }, runnableCounts);
		}

		[Fact]
		public void LeastLoadedPlacementChoosesLowerLoadBeforeBspTieBreak()
		{
			var runnableCounts = new[] { 3, 1, 1, 2 };

			Assert.Equal(1, SchedulerDispatch.SelectLeastLoadedAndReserve(runnableCounts));
			Assert.Equal(2, SchedulerDispatch.SelectLeastLoadedAndReserve(runnableCounts));
			Assert.Equal(1, SchedulerDispatch.SelectLeastLoadedAndReserve(runnableCounts));
		}

		[Fact]
		public void ConcurrentLeastLoadedPlacementRemainsBalanced()
		{
			var runnableCounts = new int[4];
			Parallel.For(0, 32, _ => SchedulerDispatch.SelectLeastLoadedAndReserve(runnableCounts));

			Assert.Equal(new[] { 8, 8, 8, 8 }, runnableCounts);
		}

		[Fact]
		public void RevokedSlotRepinsOrdinaryWorkAndIsNeverSelected()
		{
			var threads = CreateThreads(6);
			var runnableCounts = new[] { 1, 2, 0 };
			threads[3].ProcessorIndex = 1;
			threads[3].Status = System.Threading.ThreadStatus.Running;
			threads[4].ProcessorIndex = 1;
			threads[4].ProcessorPinned = true;
			threads[4].Status = System.Threading.ThreadStatus.Running;
			threads[5].ProcessorIndex = 1;
			threads[5].ProcessorPinned = true;
			threads[5].Status = System.Threading.ThreadStatus.Sleeping;

			SchedulerDispatch.RevokeProcessor(threads, 3, runnableCounts, 1);

			Assert.Equal(new[] { 3, -1, 0 }, runnableCounts);
			Assert.Equal(0, threads[3].ProcessorIndex);
			Assert.Equal(0, threads[4].ProcessorIndex);
			Assert.True(threads[4].ProcessorPinned);
			Assert.Equal(0, threads[5].ProcessorIndex);
			Assert.Equal(System.Threading.ThreadStatus.Sleeping, threads[5].Status);
			SchedulerDispatch.SetRunnableStatus(threads[5], runnableCounts, System.Threading.ThreadStatus.Running, true);
			Assert.Equal(new[] { 4, -1, 0 }, runnableCounts);
			SchedulerDispatch.SetRunnableStatus(threads[4], runnableCounts, System.Threading.ThreadStatus.Sleeping, true);
			Assert.Equal(new[] { 3, -1, 0 }, runnableCounts);
			Assert.Equal(2, SchedulerDispatch.SelectLeastLoadedAndReserve(runnableCounts));
		}

		[Fact]
		public void RunnableCountsTrackCreationSleepWakeAndTerminationTransitions()
		{
			var runnableCounts = new int[2];
			var thread = new KernelThread(2) { ProcessorIndex = 1 };

			SchedulerDispatch.SetRunnableStatus(thread, runnableCounts, System.Threading.ThreadStatus.Running, true);
			Assert.Equal(new[] { 0, 1 }, runnableCounts);
			SchedulerDispatch.SetRunnableStatus(thread, runnableCounts, System.Threading.ThreadStatus.Running, true);
			Assert.Equal(new[] { 0, 1 }, runnableCounts);

			SchedulerDispatch.SetRunnableStatus(thread, runnableCounts, System.Threading.ThreadStatus.Sleeping, true);
			Assert.Equal(new[] { 0, 0 }, runnableCounts);
			SchedulerDispatch.SetRunnableStatus(thread, runnableCounts, System.Threading.ThreadStatus.Running, true);
			Assert.Equal(new[] { 0, 1 }, runnableCounts);
			SchedulerDispatch.SetRunnableStatus(thread, runnableCounts, System.Threading.ThreadStatus.Terminating, true);
			SchedulerDispatch.SetRunnableStatus(thread, runnableCounts, System.Threading.ThreadStatus.Terminated, true);
			Assert.Equal(new[] { 0, 0 }, runnableCounts);
		}

		[Fact]
		public void IdleThreadsAreExcludedFromRunnableCounts()
		{
			var runnableCounts = new int[2];
			var idleThread = new KernelThread(0) { ProcessorIndex = 0 };

			SchedulerDispatch.SetRunnableStatus(idleThread, runnableCounts, System.Threading.ThreadStatus.Running, false);

			Assert.Equal(new[] { 0, 0 }, runnableCounts);
		}

		[Fact]
		public void IdleFallbackIsNeverNullAndDoesNotSkipFirstUser()
		{
			var threads = CreateThreads(4);
			Assert.Same(threads[0], SchedulerDispatch.Select(threads, null, 1, 0, threads[0]));
			threads[1].Status = System.Threading.ThreadStatus.Running;
			Assert.Same(threads[1], SchedulerDispatch.Select(threads, threads[0], 1, 0, threads[0]));
		}

		[Fact]
		public void RoundRobinWrapsAndKeepsOnlyRunnableThread()
		{
			var threads = CreateThreads(5);
			threads[1].Status = System.Threading.ThreadStatus.Running;
			threads[4].Status = System.Threading.ThreadStatus.Running;
			Assert.Same(threads[4], SchedulerDispatch.Select(threads, threads[1], 1, 0, threads[0]));
			Assert.Same(threads[1], SchedulerDispatch.Select(threads, threads[4], 1, 0, threads[0]));
			threads[4].Status = System.Threading.ThreadStatus.Sleeping;
			Assert.Same(threads[1], SchedulerDispatch.Select(threads, threads[1], 1, 0, threads[0]));
		}

		[Theory]
		[InlineData(System.Threading.ThreadStatus.Empty)]
		[InlineData(System.Threading.ThreadStatus.Sleeping)]
		[InlineData(System.Threading.ThreadStatus.Terminating)]
		[InlineData(System.Threading.ThreadStatus.Terminated)]
		public void NonRunnableThreadsUseProcessorPrivateIdle(System.Threading.ThreadStatus status)
		{
			var threads = CreateThreads(3);
			threads[2].Status = status;
			Assert.Same(threads[1], SchedulerDispatch.Select(threads, threads[2], 2, 1, threads[1]));
		}

		[Fact]
		public void OwnershipPreventsAnotherProcessorFromResumingSavedStack()
		{
			var threads = CreateThreads(4);
			threads[2].Status = System.Threading.ThreadStatus.Running;
			Assert.Same(threads[2], SchedulerDispatch.Select(threads, null, 2, 0, threads[0]));
			Assert.Same(threads[1], SchedulerDispatch.Select(threads, null, 2, 1, threads[1]));
			threads[3].Status = System.Threading.ThreadStatus.Running;
			Assert.Same(threads[3], SchedulerDispatch.Select(threads, null, 2, 1, threads[1]));
			Assert.Equal(0, threads[2].ProcessorIndex);
			Assert.Equal(1, threads[3].ProcessorIndex);
		}

		[Fact]
		public void PreassignedThreadsRunOnlyOnTheirAssignedProcessor()
		{
			var threads = CreateThreads(4);
			threads[2].ProcessorIndex = 1;
			threads[3].ProcessorIndex = 0;
			threads[2].Status = System.Threading.ThreadStatus.Running;
			threads[3].Status = System.Threading.ThreadStatus.Running;

			Assert.Same(threads[3], SchedulerDispatch.Select(threads, null, 2, 0, threads[0]));
			Assert.Same(threads[2], SchedulerDispatch.Select(threads, null, 2, 1, threads[1]));
			Assert.Equal(1, threads[2].ProcessorIndex);
			Assert.Equal(0, threads[3].ProcessorIndex);
		}

		[Fact]
		public void ConcurrentProcessorsClaimEachRunnableThreadOnlyOnce()
		{
			for (var round = 0; round < 100; round++)
			{
				var threads = CreateThreads(16);
				for (var index = 8; index < threads.Length; index++)
					threads[index].Status = System.Threading.ThreadStatus.Running;
				var selected = new KernelThread[8];
				Parallel.For(0, 8, processor => selected[processor] = SchedulerDispatch.Select(threads, null, 8, processor, threads[processor]));
				Assert.Equal(8, selected.Distinct().Count());
				for (var processor = 0; processor < selected.Length; processor++)
				{
					Assert.InRange(selected[processor].Index, 8u, 15u);
					Assert.Equal(processor, selected[processor].ProcessorIndex);
				}
			}
		}
	}
}
