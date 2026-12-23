// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Shows physical allocator usage and signed changes between samples.</summary>
internal sealed class MemoryPerformanceMonitorApp
{
	private const uint Background = 0xFF1B1B1B;
	private const uint Grid = 0xFF343434;
	private const uint Trace = 0xFF16B9E6;
	private readonly TaskManagerMetrics metrics;

	internal MemoryPerformanceMonitorApp(TaskManagerMetrics metrics)
	{
		this.metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
	}

	public void Render(Surface surface, GlyphCache glyphs)
	{
		var width = surface.Width;
		var height = surface.Height;
		surface.Fill(0, 0, width, height, Background);
		var total = metrics.MemoryAvailable ? FormatCapacity(metrics.TotalPages) : "--";
		var totalX = Math.Max(12, width - total.Length * 8 - 12);
		BitmapText.Draw(surface, glyphs, "Physical memory usage", 12, 6, 0xFFE0E0E0,
			new Rectangle(0, 0, Math.Max(0, totalX - 8), height));
		Draw(surface, glyphs, totalX, 6, total, 0xFFFFFFFF);
		var graphWidth = Math.Max(0, width - 24);
		var usageHeight = Math.Max(0, (height - 103) * 2 / 3);
		CPUPerformanceMonitorApp.Graph(surface, 12, 26, graphWidth, usageHeight, metrics.MemoryHistory, metrics.HistoryCount, metrics.SampleCount);
		var deltaLabelY = 26 + usageHeight + 4;
		Draw(surface, glyphs, 12, deltaLabelY, "Memory change per sample (+/-)", 0xFFE0E0E0);
		var deltaY = deltaLabelY + 18;
		var deltaHeight = Math.Max(0, height - deltaY - 55);
		var scale = DeltaScale(metrics.MemoryDeltaHistory, metrics.HistoryCount);
		var upperBound = "+" + FormatPages(scale);
		var lowerBound = "-" + FormatPages(scale);
		var labelWidth = Math.Max(upperBound.Length, lowerBound.Length) * 8;
		var showBounds = deltaHeight >= 32 && graphWidth >= labelWidth + 88;
		var deltaGraphWidth = showBounds ? graphWidth - labelWidth - 8 : graphWidth;
		DeltaGraph(surface, 12, deltaY, deltaGraphWidth, deltaHeight, metrics.MemoryDeltaHistory, metrics.HistoryCount, scale);
		if (showBounds)
		{
			var labelX = 12 + deltaGraphWidth + 8;
			Draw(surface, glyphs, labelX, deltaY, upperBound, 0xFFE0E0E0);
			Draw(surface, glyphs, labelX, deltaY + deltaHeight - 16, lowerBound, 0xFFE0E0E0);
		}
		var detailY = deltaY + deltaHeight + 3;
		Draw(surface, glyphs, 12, detailY, "60 samples", 0xFFE0E0E0);
		Draw(surface, glyphs, Math.Max(12, 12 + deltaGraphWidth - 8), detailY, "0", 0xFFE0E0E0);
		var used = metrics.MemoryAvailable ? FormatPages(metrics.UsedPages) : "--";
		var free = metrics.MemoryAvailable ? FormatPages(metrics.FreePages) : "--";
		var delta = metrics.HistoryCount == 0 ? long.MinValue : metrics.MemoryDeltaHistory[metrics.HistoryCount - 1];
		Draw(surface, glyphs, 12, detailY + 16, "Used " + used + "  Free " + free, 0xFFFFFFFF);
		Draw(surface, glyphs, 12, detailY + 32, "Delta " + FormatDelta(delta) + "  Scale +/-" + FormatPages(scale), 0xFFFFFFFF);
	}

	internal static uint DeltaScale(long[] history, int count)
	{
		long max = 1;
		for (var index = 0; index < count; index++)
		{
			var value = history[index];
			if (value != long.MinValue)
				max = Math.Max(max, Math.Abs(value));
		}
		return (uint)max;
	}

	internal static void DeltaGraph(Surface surface, int x, int y, int width, int height, long[] history, int count, uint scale)
	{
		if (width <= 0 || height <= 0)
			return;
		surface.Fill(x, y, width, height, Background);
		for (var division = 0; division <= 4; division++)
			CPUPerformanceMonitorApp.DrawLine(surface, x, y + division * (height - 1) / 4, x + width - 1, y + division * (height - 1) / 4, Grid);
		var previousX = 0;
		var previousY = 0;
		var previous = false;
		for (var index = 0; index < count; index++)
		{
			var value = history[index];
			if (value == long.MinValue)
			{
				previous = false;
				continue;
			}
			var pointX = x + (index + TaskManagerMetrics.Capacity - count) * (width - 1) / (TaskManagerMetrics.Capacity - 1);
			var pointY = y + (int)(((long)scale - value) * (height - 1) / (2L * scale));
			if (previous)
				CPUPerformanceMonitorApp.DrawLine(surface, previousX, previousY, pointX, pointY, Trace);
			else
				surface.SetPixel(pointX, pointY, Trace);
			previousX = pointX;
			previousY = pointY;
			previous = true;
		}
	}

	internal static string FormatCapacity(uint pages)
	{
		var bytes = (ulong)pages * Page.Size;
		var gib = bytes >= 1024UL * 1024 * 1024;
		var unit = gib ? 1024UL * 1024 * 1024 : 1024UL * 1024;
		var tenths = bytes * 10 / unit;
		return (tenths / 10) + "." + (tenths % 10) + (gib ? " GB" : " MB");
	}

	internal static string FormatPages(uint pages) => ((ulong)pages * Page.Size / 1024) + " KiB";

	internal static string FormatDelta(long pages) => pages == long.MinValue ? "--"
		: (pages > 0 ? "+" : pages < 0 ? "-" : "") + ((ulong)Math.Abs(pages) * Page.Size / 1024) + " KiB";

	private static void Draw(Surface surface, GlyphCache glyphs, int x, int y, string text, uint color) =>
		BitmapText.Draw(surface, glyphs, text, x, y, color, new Rectangle(0, 0, surface.Width, surface.Height));
}
