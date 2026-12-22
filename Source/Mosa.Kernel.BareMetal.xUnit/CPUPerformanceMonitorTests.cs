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
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(307, 106));
		Assert.NotEqual(0xFF1B1B1Bu, surface.GetPixel(307, 107));
	}

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}
}
