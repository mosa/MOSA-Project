// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Xunit;
using KernelThread = Mosa.Kernel.BareMetal.Thread;

namespace Mosa.Runtime
{
	[AttributeUsage(AttributeTargets.Class)]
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
		public void GeneralThreadPlacementCyclesAcrossProcessorSlots()
		{
			var nextProcessor = 0;
			var processors = Enumerable.Range(0, 7)
				.Select(_ => SchedulerDispatch.ClaimNextProcessor(ref nextProcessor, 3))
				.ToArray();

			Assert.Equal(new[] { 0, 1, 2, 0, 1, 2, 0 }, processors);
		}

		[Fact]
		public void ConcurrentGeneralThreadPlacementRemainsBalanced()
		{
			var nextProcessor = 0;
			var processors = new int[32];
			Parallel.For(0, processors.Length, index =>
				processors[index] = SchedulerDispatch.ClaimNextProcessor(ref nextProcessor, 4));

			for (var processor = 0; processor < 4; processor++)
				Assert.Equal(8, processors.Count(candidate => candidate == processor));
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
