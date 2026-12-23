// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class CPUPerformanceMonitorTests
{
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
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(307, 95));
		Assert.NotEqual(0xFF1B1B1Bu, surface.GetPixel(307, 96));
	}

	[Fact]
	public void ProcessorCountAppearsOnlyInDetails()
	{
		var surface = new Surface(560, 336, 560);
		new CPUPerformanceMonitorApp(new TaskManagerMetrics()).Render(surface, new GlyphCache(new SolidGlyphs()));

		Assert.Equal(0xFFE0E0E0u, surface.GetPixel(12, 6));
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(400, 10));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(280, 284));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(432, 284));
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(280, 300));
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
