// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;
using Xunit;
using KernelThread = Mosa.Kernel.BareMetal.Thread;
using ThreadStatus = System.Threading.ThreadStatus;

namespace Mosa.Kernel.BareMetal.xUnit;

public class TaskManagerTests
{
	[Fact]
	public void IdleTicksIncludeIdleSlotsAndMarkedWaitsOnly()
	{
		var idleThread = new KernelThread(1);
		var worker = new KernelThread(2);
		Assert.False(SchedulerStatistics.IsIdle(null, 2));
		Assert.True(SchedulerStatistics.IsIdle(idleThread, 2));
		Assert.False(SchedulerStatistics.IsIdle(worker, 2));
		worker.IdleWait = 1;
		Assert.True(SchedulerStatistics.IsIdle(worker, 2));
		worker.IdleWait = 0;
		Assert.False(SchedulerStatistics.IsIdle(worker, 2));
	}

	[Fact]
	public void IdleDispatchesDoNotIncreaseThreadTicks()
	{
		var schedulerIdle = new KernelThread(0);
		var idleWait = new KernelThread(2);
		var active = new KernelThread(3);
		idleWait.IdleWait = 1;

		SchedulerStatistics.RecordDispatch(schedulerIdle, 2);
		SchedulerStatistics.RecordDispatch(idleWait, 2);
		SchedulerStatistics.RecordDispatch(active, 2);
		SchedulerStatistics.RecordDispatch(active, 2);

		Assert.Equal(0u, schedulerIdle.Ticks);
		Assert.Equal(0u, idleWait.Ticks);
		Assert.Equal(2u, active.Ticks);
	}

	[Fact]
	public void SnapshotsIncludeOnlyActiveSlotsAndSupportBoundedPages()
	{
		var threads = new[] { new KernelThread(0), new KernelThread(1), new KernelThread(2), new KernelThread(3), new KernelThread(4) };
		threads[0].Status = ThreadStatus.Running;
		threads[0].ID = 10;
		threads[1].Status = ThreadStatus.Terminated;
		threads[2].ID = 12;
		threads[2].Name = "Test worker";
		threads[2].ProcessorIndex = 1;
		threads[2].Ticks = 99;
		threads[2].Status = ThreadStatus.Sleeping;
		threads[3].Status = ThreadStatus.Terminating;
		var page = new ThreadSnapshot[1];
		Assert.Equal(3, ThreadSnapshots.Capture(threads, page, 1));
		Assert.Equal(2u, page[0].Index);
		Assert.Equal(12u, page[0].ID);
		Assert.Equal("Test worker", page[0].Name);
		Assert.Equal(1, page[0].ProcessorIndex);
		Assert.Equal(ThreadStatus.Sleeping, page[0].Status);
		Assert.Equal(99u, page[0].Ticks);
		threads[2] = new KernelThread(2) { ID = 500, Status = ThreadStatus.Running };
		Assert.Equal(12u, page[0].ID);
		Assert.Equal(3, ThreadSnapshots.Capture(threads, Array.Empty<ThreadSnapshot>(), 5));
		Assert.Equal(0, ThreadSnapshots.Capture(null, page, 0));
		Assert.Throws<ArgumentNullException>(() => ThreadSnapshots.Capture(threads, null, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => ThreadSnapshots.Capture(threads, page, -1));
	}

	[Fact]
	public void UsageAggregatesProcessorsHandlesWrapAndMarksUnavailableSamples()
	{
		var metrics = new TaskManagerMetrics();
		var ticks = new uint[] { uint.MaxValue - 2, 100 };
		var idle = new uint[] { uint.MaxValue - 1, 50 };
		metrics.AddSample(ticks, idle, 2, 25, 100);
		Assert.False(metrics.CpuAvailable);
		Assert.Equal(-1, metrics.CpuHistory[0]);
		Assert.Equal(25, metrics.MemoryPercent);
		Assert.Equal(100u, metrics.TotalPages);
		Assert.Equal(25u, metrics.UsedPages);
		Assert.Equal(75u, metrics.FreePages);
		ticks[0] = 7; idle[0] = 3;
		ticks[1] = 110; idle[1] = 55;
		metrics.AddSample(ticks, idle, 2, 150, 100);
		Assert.True(metrics.CpuAvailable);
		Assert.Equal(50, metrics.CpuPercent);
		Assert.Equal(100, metrics.MemoryPercent);
		metrics.AddSample(ticks, idle, 2, 0, 0);
		Assert.False(metrics.CpuAvailable);
		Assert.False(metrics.MemoryAvailable);
		Assert.Equal(-1, metrics.MemoryHistory[2]);
	}

	[Theory]
	[InlineData(false, "Total: 4Mb Used: 2Mb Free: 2Mb")]
	[InlineData(true, "T: 4Mb U: 2Mb F: 2Mb")]
	public void MemorySummaryShowsTotalUsedAndFree(bool compact, string expected)
	{
		Assert.Equal(expected, TaskManagerApp.FormatMemory(1024, 512, 512, compact));
	}

	[Fact]
	public void ThreadNameDisplayUsesNameOrUnnamedFallback()
	{
		Assert.Equal("Nova Desktop", TaskManagerApp.FormatThreadName("Nova Desktop"));
		Assert.Equal("Unnamed", TaskManagerApp.FormatThreadName(null));
		Assert.Equal("Unnamed", TaskManagerApp.FormatThreadName(string.Empty));
	}

	[Fact]
	public void ThreadSummaryIncludesNonIdleCountAndTotalCores()
	{
		Assert.Equal("Core: 4 Thread: 7", TaskManagerApp.FormatThreadSummary(7, 4, 200));
		Assert.Equal("Core:4 Thread:10", TaskManagerApp.FormatThreadSummary(10, 4, 136));
		Assert.Equal("C:256 T:4096", TaskManagerApp.FormatThreadSummary(4096, 256, 136));
	}

	[Fact]
	public void SchedulerIdleSlotsAreFilteredWithoutDroppingWaitingWorkers()
	{
		var idle = new KernelThread(0) { Name = "Idle" };
		var worker = new KernelThread(2) { Name = "Idle", IdleWait = 1 };
		var otherIdle = new KernelThread(1) { Name = "Renamed" };
		var other = new KernelThread(3) { Name = "Worker" };
		var snapshots = new[]
		{
			new ThreadSnapshot(idle, ThreadStatus.Running),
			new ThreadSnapshot(worker, ThreadStatus.Sleeping),
			new ThreadSnapshot(otherIdle, ThreadStatus.Running),
			new ThreadSnapshot(other, ThreadStatus.Running)
		};

		Assert.Equal(2, TaskManagerApp.FilterIdleThreads(snapshots, snapshots.Length, 2));
		Assert.Equal(2u, snapshots[0].Index);
		Assert.Equal(3u, snapshots[1].Index);
		Assert.Equal(0, TaskManagerApp.FilterIdleThreads(snapshots, 0, 2));
	}

	[Fact]
	public void GraphSpansWidthAndDrawsZeroBaseline()
	{
		var history = new int[60];
		history[59] = 100;
		var surface = new Surface(120, 10, 120);
		TaskManagerApp.Graph(surface, 0, 0, 120, 10, history, 60, 0xFFFFFFFF);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(0, 9));
		Assert.Equal(0xFF1F3040u, surface.GetPixel(0, 8));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(119, 0));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(117, 9));
	}

	[Fact]
	public void UsageHistoryIsBoundedAndRenderingClipsAtMinimumSize()
	{
		var metrics = new TaskManagerMetrics();
		var ticks = new uint[1];
		var idle = new uint[1];
		for (var index = 0; index < 70; index++)
		{
			ticks[0]++;
			metrics.AddSample(ticks, idle, 1, (uint)index, 100);
		}
		Assert.Equal(60, metrics.HistoryCount);
		Assert.Equal(10, metrics.MemoryHistory[0]);
		Assert.Equal(69, metrics.MemoryHistory[59]);
		var app = new TaskManagerApp();
		var surface = new Surface(288, 150, 288);
		app.Render(surface, new GlyphCache(new SolidGlyphs()));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(8, 56));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(148, 56));
		app.Click(287, 149);
		app.Render(surface, new GlyphCache(new EmptyGlyphs()));
		Assert.Equal(0xFF26394Du, surface.GetPixel(0, 149));

		var compact = new Surface(288, 84, 288);
		app.Render(compact, new GlyphCache(new SolidGlyphs()));
		Assert.Equal(0xFFFFFFFFu, compact.GetPixel(8, 48));
		Assert.Equal(0xFF26394Du, compact.GetPixel(0, 64));
	}

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}

	private sealed class SolidGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0xFF;
	}
}
