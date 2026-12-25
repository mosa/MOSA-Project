// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class CPUPerformanceMonitorTests
{
	[Theory]
	[InlineData(0u, 0u, 10u, 10u, false)]
	[InlineData(0u, 0u, 10u, 11u, true)]
	[InlineData(0u, 0u, 59u, 0u, true)]
	[InlineData(100u, 99u, 10u, 11u, false)]
	[InlineData(100u, 100u, 10u, 10u, true)]
	public void RefreshUsesRtcOnlyWhenPerformanceCounterIsUnavailable(uint frequency, uint elapsed, uint previousSecond, uint currentSecond, bool expected)
	{
		Assert.Equal(expected, TaskManagerMetrics.IsRefreshDue(frequency, elapsed, previousSecond, currentSecond));
	}

	[Fact]
	public void SamplingWithoutPerformanceCounterDoesNotReadUnavailableCounter()
	{
		var metrics = new TaskManagerMetrics();

		metrics.SampleIfDue();
		metrics.SampleIfDue();

		Assert.Equal(1u, metrics.SampleCount);
		Assert.Equal(1, metrics.HistoryCount);
		Assert.False(metrics.CpuAvailable);
	}

	[Theory]
	[InlineData((byte)10, (byte)11)]
	[InlineData((byte)59, (byte)0)]
	public void ThreadMonitorSharesRtcSampleWithoutAddingZeroDurationHistory(byte firstSecond, byte nextSecond)
	{
		var previousSecond = Platform.TimeSecond;
		try
		{
			Platform.TimeSecond = firstSecond;
			var metrics = new TaskManagerMetrics();
			var threads = new TaskMonitorApp(metrics);
			var surface = new Surface(560, 336, 560);
			var glyphs = new GlyphCache(new EmptyGlyphs());

			metrics.SampleIfDue();
			threads.Render(surface, glyphs);
			threads.Render(surface, glyphs);

			Assert.Equal(1u, metrics.SampleCount);
			Assert.Equal(1, metrics.HistoryCount);

			Platform.TimeSecond = nextSecond;
			metrics.SampleIfDue();
			threads.Render(surface, glyphs);
			metrics.SampleIfDue();

			Assert.Equal(2u, metrics.SampleCount);
			Assert.Equal(2, metrics.HistoryCount);
		}
		finally
		{
			Platform.TimeSecond = previousSecond;
		}
	}

	[Fact]
	public void GraphPlotsUtilizationAcrossTheTimeWindowAndRightAlignsFreshSamples()
	{
		var history = new int[TaskManagerMetrics.Capacity];
		history[0] = 0;
		history[history.Length - 1] = 100;
		var surface = new Surface(60, 20, 60);

		CPUPerformanceMonitorApp.Graph(surface, 0, 0, 60, 20, history, history.Length);

		Assert.Equal(0xFF16B9E6u, surface.GetPixel(0, 19));
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(59, 0));

		var recent = new Surface(60, 20, 60);
		CPUPerformanceMonitorApp.Graph(recent, 0, 0, 60, 20, new[] { 50 }, 1);
		Assert.Equal(0xFF16B9E6u, recent.GetPixel(59, 10));
	}

	[Theory]
	[InlineData(120, 20, 21)]
	[InlineData(30, 10, 12)]
	public void GraphAreaHasNoBrightSeamsAtSampleBoundaries(int width, int boundary, int neighbor)
	{
		var history = new int[TaskManagerMetrics.Capacity];
		Array.Fill(history, 50);
		var surface = new Surface(width, 20, width);

		CPUPerformanceMonitorApp.Graph(surface, 0, 0, width, 20, history, history.Length);

		Assert.Equal(0xFF152F34u, surface.GetPixel(boundary, 12));
		Assert.Equal(0xFF152F34u, surface.GetPixel(neighbor, 12));
	}

	[Fact]
	public void GridMovesLeftOnNewSamplesAndContinuesAfterHistoryFills()
	{
		var metrics = new TaskManagerMetrics();
		var ticks = new uint[1];
		var idle = new uint[1];
		for (var index = 0; index < TaskManagerMetrics.Capacity; index++)
			metrics.AddSample(ticks, idle, 1, 0, 1);
		var before = new Surface(60, 101, 60);
		CPUPerformanceMonitorApp.Graph(before, 0, 0, 60, 101, metrics.CpuHistory, metrics.HistoryCount, metrics.SampleCount);

		metrics.AddSample(ticks, idle, 1, 0, 1);
		var after = new Surface(60, 101, 60);
		CPUPerformanceMonitorApp.Graph(after, 0, 0, 60, 101, metrics.CpuHistory, metrics.HistoryCount, metrics.SampleCount);

		Assert.Equal(TaskManagerMetrics.Capacity, metrics.HistoryCount);
		Assert.Equal(61u, metrics.SampleCount);
		Assert.Equal(0xFF343434u, before.GetPixel(4, 5));
		Assert.Equal(0xFF1B1B1Bu, before.GetPixel(3, 5));
		Assert.Equal(0xFF1B1B1Bu, after.GetPixel(4, 5));
		Assert.Equal(0xFF343434u, after.GetPixel(3, 5));
		Assert.Equal(0xFF343434u, after.GetPixel(0, 5));
		Assert.Equal(0xFF343434u, after.GetPixel(59, 5));
		Assert.Equal(0xFF343434u, after.GetPixel(6, 10));
	}

	[Fact]
	public void RenderMovesGridOnlyAfterAnotherSample()
	{
		var metrics = new TaskManagerMetrics();
		var app = new CPUPerformanceMonitorApp(metrics);
		var surface = new Surface(84, 240, 84);
		var glyphs = new GlyphCache(new EmptyGlyphs());
		app.Render(surface, glyphs);
		Assert.Equal(0xFF343434u, surface.GetPixel(16, 31));
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(15, 31));

		metrics.AddSample(new uint[1], new uint[1], 1, 0, 1);
		app.Render(surface, glyphs);
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(16, 31));
		Assert.Equal(0xFF343434u, surface.GetPixel(15, 31));
		app.Render(surface, glyphs);
		Assert.Equal(0xFF343434u, surface.GetPixel(15, 31));
	}

	[Fact]
	public void RenderUsesSharedCpuMetricsAndKeepsUnavailableSamplesOutOfGraph()
	{
		var metrics = new TaskManagerMetrics();
		var ticks = new uint[1];
		var idle = new uint[1];
		metrics.AddSample(ticks, idle, 1, 0, 1);
		ticks[0] = 10;
		idle[0] = 5;
		metrics.AddSample(ticks, idle, 1, 0, 1);
		ticks[0] = 20;
		idle[0] = 10;
		metrics.AddSample(ticks, idle, 1, 0, 1);
		var app = new CPUPerformanceMonitorApp(metrics);
		var surface = new Surface(320, 240, 320);

		app.Render(surface, new GlyphCache(new EmptyGlyphs()));

		Assert.True(metrics.CpuAvailable);
		Assert.Equal(50, metrics.CpuPercent);
		Assert.Equal(-1, metrics.CpuHistory[0]);
		Assert.Equal(50, metrics.CpuHistory[1]);
		Assert.Equal(50, metrics.CpuHistory[2]);
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(307, 79));
		Assert.NotEqual(0xFF1B1B1Bu, surface.GetPixel(307, 80));
	}

	[Fact]
	public void ProcessorCountAppearsOnlyInDetails()
	{
		var surface = new Surface(560, 336, 560);
		new CPUPerformanceMonitorApp(new TaskManagerMetrics()).Render(surface, new GlyphCache(new SolidGlyphs()));

		Assert.Equal(0xFFE0E0E0u, surface.GetPixel(12, 6));
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(400, 10));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(280, 247));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(432, 247));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(12, 263));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(12, 279));
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(280, 263));
	}

	[Fact]
	public void CompactMonitorShowsTopologyWhileShortMonitorKeepsGraphSpace()
	{
		var app = new CPUPerformanceMonitorApp(new TaskManagerMetrics());
		var glyphs = new GlyphCache(new SolidGlyphs());
		var compact = new Surface(320, 150, 320);
		app.Render(compact, glyphs);
		Assert.Equal(0xFFFFFFFFu, compact.GetPixel(12, 77));
		Assert.Equal(0xFFFFFFFFu, compact.GetPixel(12, 93));

		var shortWindow = new Surface(320, 149, 320);
		app.Render(shortWindow, glyphs);
		Assert.Equal(0xFF1B1B1Bu, shortWindow.GetPixel(12, 124));
	}

	[Fact]
	public void TopologyCountsObservedCoresAndSiblingsAcrossPackages()
	{
		ProcessorTopologyInfo[] processors =
		[
			Processor(0, 0, 0), Processor(1, 0, 0), Processor(2, 0, 1), Processor(3, 1, 0)
		];
		Assert.Equal("Cores 3  Max siblings 2", CPUPerformanceMonitorApp.FormatTopology(processors));
		Assert.Equal("Cores 4  Max siblings 1", CPUPerformanceMonitorApp.FormatTopology(
			[Processor(0, 0, 0), Processor(1, 0, 1), Processor(2, 0, 2), Processor(3, 0, 3)]));
	}

	[Fact]
	public void UnavailableOrPartiallyUnknownTopologyIsNotCountedAsPhysicalCores()
	{
		Assert.Equal("Cores --  Max siblings --", CPUPerformanceMonitorApp.FormatTopology([]));
		Assert.Equal("Cores --  Max siblings --", CPUPerformanceMonitorApp.FormatTopology(
			[Processor(0, 0, 0), ProcessorTopologyInfo.CreateUnknown(1, 1)]));
		Assert.Equal("CPU 0 L1D -- L1I -- L2 --", CPUPerformanceMonitorApp.FormatCaches([]));
	}

	[Fact]
	public void CacheDetailsIdentifyBootProcessorAndPreserveUnknownValues()
	{
		var cpu = new ProcessorTopologyInfo(0, 1, 0, 0, 0, 0, 0, ProcessorTopologyInfo.UnknownCoreType,
			32 * 1024, ProcessorTopologyInfo.UnknownCacheSize, 2 * 1024 * 1024);
		Assert.Equal("CPU 0 L1D 32K L1I -- L2 2M", CPUPerformanceMonitorApp.FormatCaches([cpu]));
	}

	private static ProcessorTopologyInfo Processor(int slot, uint package, uint core) =>
		new(slot, (uint)slot, package, core, core, 0, 0, ProcessorTopologyInfo.UnknownCoreType,
			ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize);

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}

	private sealed class SolidGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0xFF;
	}
}
