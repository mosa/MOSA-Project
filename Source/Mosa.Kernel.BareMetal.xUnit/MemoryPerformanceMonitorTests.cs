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
	public void CapacityUsesUsedPlusFreePages()
	{
		var metrics = new TaskManagerMetrics();
		metrics.AddSample([0u], [0u], 1, 512, 4096, 0, 0, 2048);

		Assert.Equal(512u, metrics.UsedPages);
		Assert.Equal(2048u, metrics.FreePages);
		Assert.Equal(2560u, metrics.CapacityPages);
		Assert.Equal("10.0 MB", MemoryPerformanceMonitorApp.FormatCapacity(metrics.CapacityPages));
	}

	[Fact]
	public void FormatsUnavailableAndSignedPageChanges()
	{
		Assert.Equal("--", MemoryPerformanceMonitorApp.FormatDelta(long.MinValue));
		Assert.Equal("+8 KB", MemoryPerformanceMonitorApp.FormatDelta(2));
		Assert.Equal("-4 KB", MemoryPerformanceMonitorApp.FormatDelta(-1));
		Assert.Equal("0 KB", MemoryPerformanceMonitorApp.FormatDelta(0));
		Assert.Equal("12 KB", MemoryPerformanceMonitorApp.FormatPages(3));
	}

	[Fact]
	public void ChangeRangeUsesLargestAvailableMagnitude()
	{
		Assert.Equal(1u, MemoryPerformanceMonitorApp.DeltaScale([long.MinValue, 0], 2));
		Assert.Equal(12u, MemoryPerformanceMonitorApp.DeltaScale([long.MinValue, -12, 4], 3));
		Assert.Equal(30u, MemoryPerformanceMonitorApp.DeltaScale([-12, 30, 2], 3));
		Assert.Equal(uint.MaxValue, MemoryPerformanceMonitorApp.DeltaScale([-(long)uint.MaxValue], 1));
	}

	[Fact]
	public void ChangeGraphDisplaysPositiveAndNegativeScaleLimits()
	{
		var metrics = new TaskManagerMetrics();
		metrics.AddSample([0u], [0u], 1, 10, 100);
		metrics.AddSample([0u], [0u], 1, 15, 100);
		var surface = new Surface(288, 336, 288);
		new MemoryPerformanceMonitorApp(metrics).Render(surface, new GlyphCache(new RangeGlyphs()));

		Assert.Equal(0xFFE0E0E0u, surface.GetPixel(228, 203));
		Assert.Equal(0xFFE0E0E0u, surface.GetPixel(229, 265));
	}

	[Theory]
	[InlineData(0u, "0.0 MB")]
	[InlineData(256u, "1.0 MB")]
	[InlineData(131072u, "512.0 MB")]
	[InlineData(262143u, "1023.9 MB")]
	[InlineData(262144u, "1.0 GB")]
	[InlineData(393216u, "1.5 GB")]
	[InlineData(uint.MaxValue, "16383.9 GB")]
	public void FormatsCapacityInBinaryMegabytesOrGigabytes(uint pages, string expected)
	{
		Assert.Equal(expected, MemoryPerformanceMonitorApp.FormatCapacity(pages));
	}

	[Theory]
	[InlineData(288, 212)]
	[InlineData(200, 124)]
	public void CapacityAppearsBesideHeadingWithoutOverlap(int width, int totalX)
	{
		var metrics = new TaskManagerMetrics();
		metrics.AddSample([0u], [0u], 1, 1, 131072);
		var surface = new Surface(width, 336, width);
		new MemoryPerformanceMonitorApp(metrics).Render(surface, new GlyphCache(new SolidGlyphs()));

		Assert.Equal(0xFFE0E0E0u, surface.GetPixel(12, 6));
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(totalX - 8, 6));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(totalX, 6));
		Assert.Equal(0xFF1B1B1Bu, surface.GetPixel(totalX, 23));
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
			Assert.Equal(0xFF16B9E6u, surface.GetPixel(275, 26));
			Assert.Equal(0xFF16B9E6u, surface.GetPixel(275, 79));
		}
	}

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}

	private sealed class RangeGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => character == '+' ? (byte)0x80 : character == '-' ? (byte)0x40 : (byte)0;
	}

	private sealed class SolidGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0xFF;
	}
}
