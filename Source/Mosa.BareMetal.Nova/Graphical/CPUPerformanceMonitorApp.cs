// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>A standalone view of recent scheduler CPU utilization.</summary>
internal sealed class CPUPerformanceMonitorApp
{
	private const uint Background = 0xFF1B1B1B;
	private const uint Grid = 0xFF343434;
	private const uint AreaColor = 0xFF152F34;
	private const uint Trace = 0xFF16B9E6;
	private readonly TaskManagerMetrics metrics;
	private readonly string topologyDetails;
	private readonly string cacheDetails;

	internal CPUPerformanceMonitorApp(TaskManagerMetrics metrics)
	{
		this.metrics = metrics;
		var processors = new ProcessorTopologyInfo[ProcessorInformation.TopologySlotCount];
		for (var slot = 0; slot < processors.Length; slot++)
			processors[slot] = ProcessorInformation.GetTopology(slot);
		topologyDetails = FormatTopology(processors);
		cacheDetails = FormatCaches(processors);
	}

	public void Render(Surface surface, GlyphCache glyphs)
	{
		var width = surface.Width;
		var height = surface.Height;
		surface.Fill(0, 0, width, height, Background);

		const int graphX = 12;
		const int graphY = 26;
		var graphWidth = Math.Max(0, width - graphX * 2);
		var showTopology = height >= 150;
		var graphBottom = Math.Max(graphY, height - (showTopology ? 108 : 76));
		var graphHeight = graphBottom - graphY;
		Draw(surface, glyphs, graphX, 6, "% Utilization", 0xFFE0E0E0);
		Draw(surface, glyphs, Math.Max(graphX, width - 44), 6, "100%", 0xFFE0E0E0);
		Graph(surface, graphX, graphY, graphWidth, graphHeight, metrics.CpuHistory, metrics.HistoryCount, metrics.SampleCount);

		var detailsY = graphBottom + 3;
		Draw(surface, glyphs, graphX, detailsY, "60 seconds", 0xFFE0E0E0);
		Draw(surface, glyphs, Math.Max(graphX, width - 20), detailsY, "0", 0xFFE0E0E0);
		var infoY = detailsY + 16;
		Draw(surface, glyphs, graphX, infoY, "Utilization " + (metrics.CpuAvailable ? metrics.CpuPercent + "%" : "--"), 0xFFFFFFFF);
		Draw(surface, glyphs, width / 2, infoY, "Logical processors " + Scheduler.ProcessorSlotCount, 0xFFFFFFFF);
		if (showTopology)
		{
			Draw(surface, glyphs, graphX, infoY + 16, topologyDetails, 0xFFFFFFFF);
			Draw(surface, glyphs, graphX, infoY + 32, cacheDetails, 0xFFFFFFFF);
		}
	}

	internal static string FormatTopology(ProcessorTopologyInfo[] processors)
	{
		if (processors.Length == 0)
			return "Cores --  Max siblings --";
		var cores = 0;
		var maxSiblings = 0;
		for (var slot = 0; slot < processors.Length; slot++)
		{
			var processor = processors[slot];
			if (processor.PackageId == ProcessorTopologyInfo.UnknownId || processor.CoreId == ProcessorTopologyInfo.UnknownId)
				return "Cores --  Max siblings --";
			var siblings = 0;
			var first = true;
			for (var other = 0; other < processors.Length; other++)
			{
				if (processors[other].PackageId == processor.PackageId && processors[other].CoreId == processor.CoreId)
				{
					siblings++;
					if (other < slot)
						first = false;
				}
			}
			if (first)
				cores++;
			maxSiblings = Math.Max(maxSiblings, siblings);
		}
		return "Cores " + cores + "  Max siblings " + maxSiblings;
	}

	internal static string FormatCaches(ProcessorTopologyInfo[] processors)
	{
		if (processors.Length == 0)
			return "CPU 0 L1D -- L1I -- L2 --";
		var cpu = processors[0];
		return "CPU 0 L1D " + FormatCache(cpu.L1DataCacheBytes) + " L1I " + FormatCache(cpu.L1InstructionCacheBytes)
			+ " L2 " + FormatCache(cpu.L2CacheBytes);
	}

	private static string FormatCache(ulong bytes)
	{
		if (bytes == ProcessorTopologyInfo.UnknownCacheSize)
			return "--";
		if (bytes != 0 && bytes % (1024UL * 1024) == 0)
			return (bytes / (1024UL * 1024)) + "M";
		if (bytes != 0 && bytes % 1024 == 0)
			return (bytes / 1024) + "K";
		return bytes + "B";
	}

	internal static void Graph(Surface surface, int x, int y, int width, int height, int[] history, int count, uint sampleCount = 0)
	{
		surface.Fill(x, y, width, height, Background);
		if (width <= 0 || height <= 0)
			return;

		var previousX = 0;
		var previousY = 0;
		var hasPrevious = false;
		for (var index = 0; index < count; index++)
		{
			var value = history[index];
			if (value < 0)
			{
				hasPrevious = false;
				continue;
			}
			var pointX = x + (index + TaskManagerMetrics.Capacity - count) * (width - 1) / (TaskManagerMetrics.Capacity - 1);
			var pointY = y + height - 1 - Math.Min(100, value) * (height - 1) / 100;
			if (hasPrevious)
				DrawArea(surface, previousX, previousY, pointX, pointY, y + height - 1);
			previousX = pointX;
			previousY = pointY;
			hasPrevious = true;
		}

		for (var division = 0; division <= 10; division++)
		{
			var gridY = y + division * (height - 1) / 10;
			DrawLine(surface, x, gridY, x + width - 1, gridY, Grid);
		}
		const int gridSamples = 4;
		var phase = (gridSamples - (int)(sampleCount % gridSamples)) % gridSamples;
		for (var sample = phase; sample < TaskManagerMetrics.Capacity; sample += gridSamples)
		{
			var gridX = x + sample * (width - 1) / (TaskManagerMetrics.Capacity - 1);
			DrawLine(surface, gridX, y, gridX, y + height - 1, Grid);
		}
		DrawLine(surface, x, y, x, y + height - 1, Grid);
		DrawLine(surface, x + width - 1, y, x + width - 1, y + height - 1, Grid);

		previousX = 0;
		previousY = 0;
		hasPrevious = false;
		for (var index = 0; index < count; index++)
		{
			var value = history[index];
			if (value < 0)
			{
				hasPrevious = false;
				continue;
			}
			var pointX = x + (index + TaskManagerMetrics.Capacity - count) * (width - 1) / (TaskManagerMetrics.Capacity - 1);
			var pointY = y + height - 1 - Math.Min(100, value) * (height - 1) / 100;
			if (hasPrevious)
				DrawLine(surface, previousX, previousY, pointX, pointY, Trace);
			else
				surface.SetPixel(pointX, pointY, Trace);
			previousX = pointX;
			previousY = pointY;
			hasPrevious = true;
		}
	}

	private static void DrawArea(Surface surface, int x0, int y0, int x1, int y1, int bottom)
	{
		var left = Math.Min(x0, x1);
		var right = Math.Max(x0, x1);
		for (var x = left; x <= right; x++)
		{
			var y = x0 == x1 ? Math.Min(y0, y1) : y0 + (y1 - y0) * (x - x0) / (x1 - x0);
			var top = Math.Min(bottom, y);
			surface.Fill(x, top, 1, bottom - top + 1, AreaColor);
		}
	}

	internal static void DrawLine(Surface surface, int x0, int y0, int x1, int y1, uint color)
	{
		var dx = Math.Abs(x1 - x0);
		var sx = x0 < x1 ? 1 : -1;
		var dy = -Math.Abs(y1 - y0);
		var sy = y0 < y1 ? 1 : -1;
		var error = dx + dy;
		while (true)
		{
			surface.SetPixel(x0, y0, color);
			if (x0 == x1 && y0 == y1)
				return;
			var doubledError = 2 * error;
			if (doubledError >= dy)
			{
				error += dy;
				x0 += sx;
			}
			if (doubledError <= dx)
			{
				error += dx;
				y0 += sy;
			}
		}
	}

	private static void Draw(Surface surface, GlyphCache glyphs, int x, int y, string text, uint color)
	{
		BitmapText.Draw(surface, glyphs, text, x, y, color, new Rectangle(0, 0, surface.Width, surface.Height));
	}
}
