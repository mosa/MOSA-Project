// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Read-only, periodically refreshed scheduler and physical-page observations.</summary>
internal sealed class TaskManagerApp
{
	private readonly ThreadSnapshot[] threads = new ThreadSnapshot[(int)Scheduler.ThreadSlotCount];
	private readonly TaskManagerMetrics metrics;
	private int page;
	private int lastPage;
	private int width;
	private int height;

	public TaskManagerApp() : this(new TaskManagerMetrics())
	{
	}

	internal TaskManagerApp(TaskManagerMetrics metrics)
	{
		this.metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
	}

	internal int? CpuPercent => metrics.CpuAvailable ? metrics.CpuPercent : null;

	public void Render(Surface surface, GlyphCache glyphs)
	{
		width = surface.Width;
		height = surface.Height;
		SampleIfDue();
		var coreCount = Scheduler.ProcessorSlotCount;
		var count = FilterIdleThreads(threads, Scheduler.CaptureActiveThreads(threads), coreCount);
		var graphHeight = Math.Min(height >= 220 ? 48 : 24, Math.Max(0, height - 68));
		var memoryY = 28 + graphHeight + 4;
		var headerY = memoryY + 20;
		var rowY = headerY + 16;
		var footerY = Math.Max(0, height - 20);
		var rows = Math.Max(1, (footerY - rowY) / 16);
		lastPage = count == 0 ? 0 : (count - 1) / rows;
		page = Math.Min(page, lastPage);
		surface.Fill(0, 0, width, height, 0xFF101820);
		var mid = width / 2;
		Draw(surface, glyphs, 8, 8, "CPU " + (metrics.CpuAvailable ? metrics.CpuPercent + "%" : "--"), 0xFFFFFFFF);
		var memoryPercent = metrics.MemoryAvailable ? metrics.MemoryPercent + "%" : "--";
		Draw(surface, glyphs, mid + 4, 8, "Memory " + memoryPercent, 0xFFFFFFFF);
		var memory = metrics.MemoryAvailable
			? FormatMemory(metrics.TotalPages, metrics.UsedPages, metrics.FreePages, width < 440)
			: "Memory unavailable";
		Graph(surface, 8, 28, Math.Max(0, mid - 12), graphHeight, metrics.CpuHistory, metrics.HistoryCount, 0xFF55DDAA);
		Graph(surface, mid + 4, 28, Math.Max(0, width - mid - 12), graphHeight, metrics.MemoryHistory, metrics.HistoryCount, 0xFF55AAFF);
		BitmapText.Draw(surface, glyphs, FormatThreadSummary(count, coreCount, mid - 8), 8, memoryY, 0xFFFFFFFF,
			new Rectangle(0, 0, mid, surface.Height));
		Draw(surface, glyphs, mid + 4, memoryY, memory, 0xFFFFFFFF);
		DrawThreadRow(surface, glyphs, headerY, "Slot", "Thread ID", "Core", "State", "Ticks", "Name", 0xFF80C8FF);
		var start = page * rows;
		var end = Math.Min(count, start + rows);
		for (var index = start; index < end; index++)
		{
			var thread = threads[index];
			var cpu = thread.ProcessorIndex < 0 ? "-" : thread.ProcessorIndex.ToString();
			DrawThreadRow(surface, glyphs, rowY + (index - start) * 16,
				thread.Index.ToString(), thread.ID.ToString(), cpu, StatusName(thread.Status), thread.Ticks.ToString(), FormatThreadName(thread.Name), 0xFFFFFFFF);
		}
		var footer = footerY;
		surface.Fill(0, footer, width, 20, 0xFF26394D);
		Draw(surface, glyphs, 8, footer + 2, "< Prev", page > 0 ? 0xFFFFFFFF : 0xFF8290A0);
		Draw(surface, glyphs, Math.Max(72, width / 2 - 32), footer + 2, (page + 1) + "/" + (lastPage + 1), 0xFFFFFFFF);
		Draw(surface, glyphs, Math.Max(0, width - 56), footer + 2, "Next >", page < lastPage ? 0xFFFFFFFF : 0xFF8290A0);
	}

	internal static string FormatThreadName(string name) => string.IsNullOrEmpty(name) ? "Unnamed" : name;

	internal static int FilterIdleThreads(ThreadSnapshot[] snapshots, int count, int coreCount)
	{
		var visible = 0;
		for (var index = 0; index < count; index++)
			if (snapshots[index].Index >= (uint)coreCount)
				snapshots[visible++] = snapshots[index];
		return visible;
	}

	internal static string FormatThreadSummary(int threadCount, int coreCount, int availableWidth)
	{
		var text = "Core: " + coreCount + " Thread: " + threadCount;
		if (text.Length * 8 <= availableWidth)
			return text;
		text = "Core:" + coreCount + " Thread:" + threadCount;
		return text.Length * 8 <= availableWidth ? text : "C:" + coreCount + " T:" + threadCount;
	}

	internal static string FormatMemory(uint totalPages, uint usedPages, uint freePages, bool compact)
	{
		var total = (ulong)totalPages * Page.Size / (1024 * 1024);
		var used = (ulong)usedPages * Page.Size / (1024 * 1024);
		var free = (ulong)freePages * Page.Size / (1024 * 1024);
		return compact
			? "T: " + total + "Mb U: " + used + "Mb F: " + free + "Mb"
			: "Total: " + total + "Mb Used: " + used + "Mb Free: " + free + "Mb";
	}

	private static void DrawThreadRow(Surface surface, GlyphCache glyphs, int y,
		string slot, string id, string core, string state, string ticks, string name, uint color)
	{
		Draw(surface, glyphs, 8, y, slot, color);
		Draw(surface, glyphs, 64, y, id, color);
		Draw(surface, glyphs, 152, y, core, color);
		Draw(surface, glyphs, 200, y, state, color);
		Draw(surface, glyphs, 296, y, ticks, color);
		Draw(surface, glyphs, 344, y, name, color);
	}

	internal void SampleIfDue() => metrics.SampleIfDue();

	public void Click(int x, int y)
	{
		if (x < 0 || x >= width || y < Math.Max(0, height - 20) || y >= height)
			return;
		if (x < 64 && page > 0)
			page--;
		else if (x >= width - 64 && page < lastPage)
			page++;
	}

	public void KeyPressed(Key key)
	{
		if (key == null)
			return;
		switch (key.KeyType)
		{
			case KeyType.PageUp:
			case KeyType.UpArrow:
			case KeyType.LeftArrow:
				if (page > 0) page--;
				break;
			case KeyType.PageDown:
			case KeyType.DownArrow:
			case KeyType.RightArrow:
				if (page < lastPage) page++;
				break;
			case KeyType.Home: page = 0; break;
			case KeyType.End: page = lastPage; break;
		}
	}

	private static string StatusName(ThreadStatus status) => status switch
	{
		ThreadStatus.Running => "Running",
		ThreadStatus.Sleeping => "Sleeping",
		ThreadStatus.Terminating => "Terminating",
		_ => "Unknown"
	};

	internal static void Graph(Surface surface, int x, int y, int width, int height, int[] history, int count, uint color)
	{
		surface.Fill(x, y, width, height, 0xFF1F3040);
		if (width <= 0 || height <= 0)
			return;
		for (var column = 0; column < width; column++)
		{
			var sample = column * TaskManagerMetrics.Capacity / width - (TaskManagerMetrics.Capacity - count);
			if (sample < 0 || sample >= count || history[sample] < 0)
				continue;
			var bar = Math.Max(1, history[sample] * height / 100);
			surface.Fill(x + column, y + height - bar, 1, bar, color);
		}
	}

	private static void Draw(Surface surface, GlyphCache glyphs, int x, int y, string text, uint color)
	{
		BitmapText.Draw(surface, glyphs, text, x, y, color, new Rectangle(0, 0, surface.Width, surface.Height));
	}
}

/// <summary>Tick-sampled CPU utilization and allocator-page history; -1 marks an unavailable sample.</summary>
internal sealed class TaskManagerMetrics
{
	internal const int Capacity = 60;
	private readonly uint[] previousTicks = new uint[256];
	private readonly uint[] previousIdle = new uint[256];
	private readonly uint[] ticks = new uint[256];
	private readonly uint[] idle = new uint[256];
	private bool initialized;
	private bool sampled;
	private uint lastSampleTime;
	internal readonly int[] CpuHistory = new int[Capacity];
	internal readonly int[] MemoryHistory = new int[Capacity];
	internal int HistoryCount { get; private set; }
	internal uint SampleCount { get; private set; }
	internal int CpuPercent { get; private set; }
	internal int MemoryPercent { get; private set; }
	internal bool CpuAvailable { get; private set; }
	internal bool MemoryAvailable { get; private set; }
	internal uint UsedPages { get; private set; }
	internal uint TotalPages { get; private set; }
	internal uint FreePages => TotalPages - UsedPages;

	internal void SampleIfDue()
	{
		var frequency = Platform.GetPerformanceCounterFrequency();
		var now = Platform.ReadPerformanceCounter();
		if (sampled && frequency != 0 && ((now - lastSampleTime) & Platform.GetPerformanceCounterMask()) < frequency)
			return;
		lastSampleTime = now;
		sampled = true;
		var processors = Scheduler.ProcessorSlotCount;
		for (var index = 0; index < processors; index++)
		{
			// Read idle first: an interrupt may occur between the two reads.
			idle[index] = Scheduler.GetProcessorIdleClockTicks(index);
			ticks[index] = Scheduler.GetProcessorClockTicks(index);
		}
		AddSample(ticks, idle, processors, PageFrameAllocator.UsedPages, PageFrameAllocator.TotalPages);
	}

	internal void AddSample(uint[] ticks, uint[] idle, int processors, uint usedPages, uint totalPages)
	{
		ulong totalDelta = 0;
		ulong idleDelta = 0;
		for (var index = 0; index < processors; index++)
		{
			if (initialized)
			{
				var elapsed = unchecked(ticks[index] - previousTicks[index]);
				var idleElapsed = unchecked(idle[index] - previousIdle[index]);
				totalDelta += elapsed;
				idleDelta += Math.Min(idleElapsed, elapsed);
			}
			previousTicks[index] = ticks[index];
			previousIdle[index] = idle[index];
		}
		initialized = true;
		CpuAvailable = totalDelta != 0;
		CpuPercent = CpuAvailable ? (int)((totalDelta - idleDelta) * 100 / totalDelta) : 0;
		MemoryAvailable = totalPages != 0;
		UsedPages = Math.Min(usedPages, totalPages);
		TotalPages = totalPages;
		MemoryPercent = MemoryAvailable ? (int)((ulong)UsedPages * 100 / totalPages) : 0;
		if (HistoryCount == Capacity)
		{
			for (var i = 1; i < Capacity; i++)
			{
				CpuHistory[i - 1] = CpuHistory[i];
				MemoryHistory[i - 1] = MemoryHistory[i];
			}
		}
		else
			HistoryCount++;
		CpuHistory[HistoryCount - 1] = CpuAvailable ? CpuPercent : -1;
		MemoryHistory[HistoryCount - 1] = MemoryAvailable ? MemoryPercent : -1;
		SampleCount = unchecked(SampleCount + 1);
	}
}
