// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Windows;
using Xunit;
using KernelThread = Mosa.Kernel.BareMetal.Thread;
using ThreadStatus = System.Threading.ThreadStatus;

namespace Mosa.Kernel.BareMetal.xUnit;

public class TaskMonitorTests
{
	private static ThreadSnapshot Snapshot(uint slot, uint id, string name, uint runTicks, int processor = 0) =>
		new ThreadSnapshot(new KernelThread(slot) { ID = id, Name = name, RunTicks = runTicks, ProcessorIndex = processor }, ThreadStatus.Running);

	[Fact]
	public void ClockTicksAreCreditedOnlyToNonIdleThreads()
	{
		var schedulerIdle = new KernelThread(0);
		var idleWait = new KernelThread(2) { IdleWait = 1 };
		var active = new KernelThread(3);

		Assert.True(SchedulerStatistics.RecordClockTick(schedulerIdle, 2));
		Assert.True(SchedulerStatistics.RecordClockTick(idleWait, 2));
		Assert.False(SchedulerStatistics.RecordClockTick(active, 2));
		Assert.False(SchedulerStatistics.RecordClockTick(active, 2));
		Assert.False(SchedulerStatistics.RecordClockTick(null, 2));

		Assert.Equal(0u, schedulerIdle.RunTicks);
		Assert.Equal(0u, idleWait.RunTicks);
		Assert.Equal(2u, active.RunTicks);
		Assert.Equal(0u, active.Ticks);
	}

	[Fact]
	public void CpuIsUnknownUntilThreadHasTwoSamples()
	{
		var app = new TaskMonitorApp(new TaskManagerMetrics(), 8);
		app.AddSample([Snapshot(2, 10, "A", 5)], 1, 0);
		Assert.Equal(-1, app.GetCpuTenths(0));

		app.AddSample([Snapshot(2, 10, "A", 30), Snapshot(3, 11, "B", 7)], 2, 100);
		Assert.Equal(10u, app.GetRow(0).ID);
		Assert.Equal(250, app.GetCpuTenths(0));
		Assert.Equal(-1, app.GetCpuTenths(1));
	}

	[Fact]
	public void ReusedSlotWithNewIdentityRestartsCpuSampling()
	{
		var app = new TaskMonitorApp(new TaskManagerMetrics(), 8);
		app.AddSample([Snapshot(2, 10, "A", 5)], 1, 100);
		app.AddSample([Snapshot(2, 12, "A", 50)], 1, 100);
		Assert.Equal(-1, app.GetCpuTenths(0));
	}

	[Fact]
	public void ThreadMissingFromSampleRestartsCpuSampling()
	{
		var app = new TaskMonitorApp(new TaskManagerMetrics(), 8);
		app.AddSample([Snapshot(2, 10, "A", 5)], 1, 100);
		app.AddSample([], 0, 100);
		app.AddSample([Snapshot(2, 10, "A", 20)], 1, 100);
		Assert.Equal(-1, app.GetCpuTenths(0));
	}

	[Fact]
	public void SortsByCpuByDefaultThenNameAndThreadId()
	{
		var app = new TaskMonitorApp(new TaskManagerMetrics(), 8);
		app.AddSample([Snapshot(2, 30, "beta", 0), Snapshot(3, 20, "Alpha", 0), Snapshot(4, 10, null, 0)], 3, 0);
		app.AddSample([Snapshot(2, 30, "beta", 10), Snapshot(3, 20, "Alpha", 40), Snapshot(4, 10, null, 10)], 3, 100);

		Assert.Equal(TaskMonitorSort.Cpu, app.Sort);
		Assert.Equal(new uint[] { 20, 10, 30 }, Ids(app));

		app.SetSort(TaskMonitorSort.Name);
		Assert.Equal(new uint[] { 20, 30, 10 }, Ids(app));

		app.SetSort(TaskMonitorSort.ThreadId);
		Assert.Equal(new uint[] { 10, 20, 30 }, Ids(app));
	}

	[Fact]
	public void KeyboardAndColumnHeadersChangeSortOrder()
	{
		var app = new TaskMonitorApp(new TaskManagerMetrics(), 8);
		app.Render(new Surface(560, 200, 560), new GlyphCache(new EmptyGlyphs()));

		app.KeyPressed(new Key { Character = 'n' });
		Assert.Equal(TaskMonitorSort.Name, app.Sort);
		app.KeyPressed(new Key { Character = 'I' });
		Assert.Equal(TaskMonitorSort.ThreadId, app.Sort);
		app.Click(52, 10);
		Assert.Equal(TaskMonitorSort.Cpu, app.Sort);
		app.Click(108, 10);
		Assert.Equal(TaskMonitorSort.Time, app.Sort);
		app.Click(180, 10);
		Assert.Equal(TaskMonitorSort.State, app.Sort);
		app.Click(272, 10);
		Assert.Equal(TaskMonitorSort.Core, app.Sort);
		app.Click(312, 10);
		Assert.Equal(TaskMonitorSort.Priority, app.Sort);
		app.Click(384, 10);
		Assert.Equal(TaskMonitorSort.Name, app.Sort);
		app.Click(20, 10);
		Assert.Equal(TaskMonitorSort.ThreadId, app.Sort);
		app.Click(100, 30);
		Assert.Equal(TaskMonitorSort.ThreadId, app.Sort);
	}

	[Fact]
	public void AdditionalColumnsSortDisplayedValuesAndBreakTiesById()
	{
		var metrics = new TaskManagerMetrics();
		metrics.AddSample([0u, 0u], [0u, 0u], 2, 1, 2);
		metrics.AddSample([100u, 1000u], [0u, 0u], 2, 1, 2, 1000, 1000);
		var app = new TaskMonitorApp(metrics, 8);
		app.Render(new Surface(560, 200, 560), new GlyphCache(new EmptyGlyphs()));
		var a = new KernelThread(2) { ID = 30, ProcessorIndex = 0, RunTicks = 250, Priority = Mosa.Kernel.BareMetal.SchedulerPriority.High };
		var b = new KernelThread(3) { ID = 20, ProcessorIndex = 1, RunTicks = 1000, Priority = Mosa.Kernel.BareMetal.SchedulerPriority.Low };
		var c = new KernelThread(4) { ID = 10, ProcessorIndex = 1, RunTicks = 250, Priority = Mosa.Kernel.BareMetal.SchedulerPriority.Medium };
		app.AddSample([new ThreadSnapshot(a, ThreadStatus.Sleeping), new ThreadSnapshot(b, ThreadStatus.Running), new ThreadSnapshot(c, ThreadStatus.Terminating)], 3, 0);

		app.Click(108, 10);
		Assert.Equal(new uint[] { 30, 20, 10 }, Ids(app));
		app.Click(180, 10);
		Assert.Equal(new uint[] { 20, 30, 10 }, Ids(app));
		app.Click(272, 10);
		Assert.Equal(new uint[] { 30, 10, 20 }, Ids(app));
		app.Click(312, 10);
		Assert.Equal(new uint[] { 30, 10, 20 }, Ids(app));
	}

	[Fact]
	public void SelectedHeadingIsUnderlined()
	{
		var app = new TaskMonitorApp(new TaskManagerMetrics(), 8);
		var surface = new Surface(560, 200, 560);
		var glyphs = new GlyphCache(new EmptyGlyphs());
		app.Render(surface, glyphs);
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(52, 23));
		Assert.Equal(0xFF343434u, surface.GetPixel(12, 23));
		app.Click(12, 10);
		app.Render(surface, glyphs);
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(12, 23));
		Assert.Equal(0xFF343434u, surface.GetPixel(52, 23));
	}

	[Theory]
	[InlineData(0u, "0")]
	[InlineData(9999u, "9999")]
	[InlineData(10000u, "####")]
	[InlineData(uint.MaxValue, "####")]
	public void FormatsThreadIdsWithinFourCharacters(uint id, string expected) => Assert.Equal(expected, TaskMonitorApp.FormatThreadId(id));

	[Theory]
	[InlineData(-1, "--")]
	[InlineData(0, "0.0")]
	[InlineData(5, "0.5")]
	[InlineData(1000, "100.0")]
	public void FormatsCpuTenths(int tenths, string expected) => Assert.Equal(expected, TaskMonitorApp.FormatCpu(tenths));

	[Fact]
	public void CompareNamesIsCaseInsensitiveAndOrdinal()
	{
		Assert.True(TaskMonitorApp.CompareNames("alpha", "Beta") < 0);
		Assert.Equal(0, TaskMonitorApp.CompareNames("Worker", "worker"));
		Assert.True(TaskMonitorApp.CompareNames("Work", "Worker") < 0);
	}

	[Fact]
	public void RunTimeUsesMeasuredProcessorTickRate()
	{
		var metrics = new TaskManagerMetrics();
		Assert.False(metrics.TryGetRunTenths(100, 0, out _));

		metrics.AddSample([0u, 0u], [0u, 0u], 2, 1, 2);
		// One second: processor 0 ticks at 100 Hz and processor 1 at 1000 Hz.
		metrics.AddSample([100u, 1000u], [0u, 0u], 2, 1, 2, 3579545, 3579545);

		Assert.True(metrics.TryGetRunTenths(250, 0, out var tenths));
		Assert.Equal(25UL, tenths);
		Assert.True(metrics.TryGetRunTenths(250, 1, out tenths));
		Assert.Equal(2UL, tenths);
		// Sleeping threads have no processor, so the average 550 Hz rate is used.
		Assert.True(metrics.TryGetRunTenths(1100, -1, out tenths));
		Assert.Equal(20UL, tenths);
	}

	[Fact]
	public void FrequencyChangeResetsProcessorCalibration()
	{
		var metrics = new TaskManagerMetrics();
		metrics.AddSample([0u, 0u], [0u, 0u], 2, 1, 2);
		metrics.AddSample([100u, 1000u], [0u, 0u], 2, 1, 2, 1000, 1000);
		metrics.AddSample([300u, 1000u], [0u, 0u], 1, 1, 2, 2000, 2000);
		metrics.AddSample([500u, 1500u], [0u, 0u], 2, 1, 2, 2000, 2000);

		Assert.True(metrics.TryGetRunTenths(200, 0, out var tenths));
		Assert.Equal(10UL, tenths);
		Assert.True(metrics.TryGetRunTenths(500, 1, out tenths));
		Assert.Equal(20UL, tenths);
	}

	[Theory]
	[InlineData(400, 200)]
	[InlineData(288, 84)]
	[InlineData(40, 10)]
	[InlineData(1, 1)]
	public void RendersAtSmallAndNormalSizes(int width, int height)
	{
		var app = new TaskMonitorApp(new TaskManagerMetrics(), 8);
		app.AddSample([Snapshot(2, 10, "Worker", 0)], 1, 0);
		var surface = new Surface(width, height, width);
		app.Render(surface, new GlyphCache(new SolidGlyphs()));
	}

	private static uint[] Ids(TaskMonitorApp app)
	{
		var ids = new uint[app.Count];
		for (var index = 0; index < ids.Length; index++)
			ids[index] = app.GetRow(index).ID;
		return ids;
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
