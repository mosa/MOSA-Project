// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class MemoryPerformanceMonitorTests
{
	[Fact]
	public void SamplesTrackChangesAndResetAcrossMissingOrChangedCapacity()
	{
		var metrics = new TaskManagerMetrics();
		var ticks = new uint[1];
		var idle = new uint[1];
		foreach (var sample in new (uint used, uint total)[] { (20, 100), (25, 100), (22, 100), (22, 100), (0, 0), (30, 100), (30, 200), (250, 200) })
			metrics.AddSample(ticks, idle, 1, sample.used, sample.total);

		Assert.Equal(new long[] { long.MinValue, 5, -3, 0, long.MinValue, long.MinValue, long.MinValue, 170 }, metrics.MemoryDeltaHistory[..metrics.HistoryCount]);
		Assert.Equal(200u, metrics.UsedPages);
	}

	[Fact]
	public void HistoryRollsAndPreservesSignedChanges()
	{
		var metrics = new TaskManagerMetrics();
		for (uint index = 0; index < 65; index++)
			metrics.AddSample(new uint[1], new uint[1], 1, index, 100);
		Assert.Equal(TaskManagerMetrics.Capacity, metrics.HistoryCount);
		Assert.All(metrics.MemoryDeltaHistory, value => Assert.Equal(1, value));
	}

	[Fact]
	public void GraphShowsPositiveNegativeAndGapsAroundZero()
	{
		var values = new long[] { 4, long.MinValue, -4, 0 };
		var surface = new Surface(60, 21, 60);
		var scale = MemoryPerformanceMonitorApp.DeltaScale(values, values.Length);
		MemoryPerformanceMonitorApp.DeltaGraph(surface, 0, 0, 60, 21, values, values.Length, scale);
		Assert.Equal(4u, scale);
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(56, 0));
		Assert.NotEqual(0xFF16B9E6u, surface.GetPixel(57, 10));
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(58, 20));
		Assert.Equal(0xFF16B9E6u, surface.GetPixel(59, 10));
	}

	[Fact]
	public void FormatsUnavailableAndSignedPageChanges()
	{
		Assert.Equal("--", MemoryPerformanceMonitorApp.FormatDelta(long.MinValue));
		Assert.Equal("+8 KiB", MemoryPerformanceMonitorApp.FormatDelta(2));
		Assert.Equal("-4 KiB", MemoryPerformanceMonitorApp.FormatDelta(-1));
		Assert.Equal("0 KiB", MemoryPerformanceMonitorApp.FormatDelta(0));
		Assert.Equal("12 KiB", MemoryPerformanceMonitorApp.FormatPages(3));
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(32, 24)]
	[InlineData(288, 150)]
	[InlineData(560, 336)]
	public void RenderHandlesSmallAndNormalSurfaces(int width, int height)
	{
		var metrics = new TaskManagerMetrics();
		metrics.AddSample(new uint[1], new uint[1], 1, 1, 2);
		metrics.AddSample(new uint[1], new uint[1], 1, 2, 2);
		var surface = new Surface(width, height, width);
		new MemoryPerformanceMonitorApp(metrics).Render(surface, new GlyphCache(new EmptyGlyphs()));
		if (width == 288 && height == 150)
		{
			Assert.Equal(0xFF16B9E6u, surface.GetPixel(275, 48));
			Assert.Equal(0xFF16B9E6u, surface.GetPixel(275, 86));
		}
	}

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}
}
