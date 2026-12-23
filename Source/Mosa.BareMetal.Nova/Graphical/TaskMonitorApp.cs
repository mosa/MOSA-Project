// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal enum TaskMonitorSort
{
	Cpu,
	Name,
	ThreadId,
	Time,
	State,
	Core,
	Priority
}

/// <summary>Lists non-idle scheduler threads with per-sample CPU usage and total running time.</summary>
internal sealed class TaskMonitorApp
{
	private const uint Background = 0xFF1B1B1B;
	private const uint Grid = 0xFF343434;
	private const uint Accent = 0xFF16B9E6;
	private const int HeaderY = 6;
	private const int RowY = 26;
	private const int RowHeight = 16;
	private const int FooterHeight = 20;
	private const int IdColumn = 12;
	private const int CpuColumn = 52;
	private const int TimeColumn = 108;
	private const int StateColumn = 180;
	private const int CoreColumn = 272;
	private const int PriorityColumn = 312;
	private const int NameColumn = 384;

	private readonly TaskManagerMetrics metrics;
	private readonly ThreadSnapshot[] capture;
	private readonly ThreadSnapshot[] rows;
	private readonly int[] cpuTenths;
	private readonly uint[] previousRunTicks;
	private readonly uint[] previousIds;
	private readonly uint[] previousSample;
	private readonly uint[] processorTicks = new uint[256];
	private bool hasProcessorTicks;
	private uint sampleNumber;
	private uint lastMetricsSample;
	private bool captured;
	private int count;
	private int page;
	private int lastPage;
	private int width;
	private int height;

	internal TaskMonitorApp(TaskManagerMetrics metrics) : this(metrics, (int)Scheduler.ThreadSlotCount)
	{
	}

	internal TaskMonitorApp(TaskManagerMetrics metrics, int slots)
	{
		this.metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
		capture = new ThreadSnapshot[slots];
		rows = new ThreadSnapshot[slots];
		cpuTenths = new int[slots];
		previousRunTicks = new uint[slots];
		previousIds = new uint[slots];
		previousSample = new uint[slots];
	}

	internal TaskMonitorSort Sort { get; private set; } = TaskMonitorSort.Cpu;
	internal int Count => count;
	internal ThreadSnapshot GetRow(int index) => rows[index];

	internal static string FormatThreadId(uint id) => id <= 9999 ? id.ToString() : "####";
	internal static string FormatThreadName(string name) => string.IsNullOrEmpty(name) ? "Unnamed" : name;

	internal static int FilterIdleThreads(ThreadSnapshot[] snapshots, int count, int coreCount)
	{
		var visible = 0;
		for (var index = 0; index < count; index++)
			if (snapshots[index].Index >= (uint)coreCount)
				snapshots[visible++] = snapshots[index];
		return visible;
	}

	/// <summary>CPU usage of a row in tenths of a percent, or -1 before two samples of the thread exist.</summary>
	internal int GetCpuTenths(int index) => cpuTenths[index];

	public void Render(Surface surface, GlyphCache glyphs)
	{
		width = surface.Width;
		height = surface.Height;
		WindowsDesktop.TraceStartup("Sampling thread metrics...");
		metrics.SampleIfDue();
		if (!captured || metrics.SampleCount != lastMetricsSample)
		{
			lastMetricsSample = metrics.SampleCount;
			captured = true;
			WindowsDesktop.TraceStartup("Capturing threads...");
			Capture();
		}

		WindowsDesktop.TraceStartup("Drawing thread monitor...");
		surface.Fill(0, 0, width, height, Background);
		DrawRow(surface, glyphs, HeaderY, "ID", "CPU %", "Time (s)", "State", "Core", "Priority", "Name", 0xFF80C8FF);
		surface.Fill(0, HeaderY + 17, width, 1, Grid);
		var selectedX = Sort switch
		{
			TaskMonitorSort.ThreadId => IdColumn,
			TaskMonitorSort.Cpu => CpuColumn,
			TaskMonitorSort.Time => TimeColumn,
			TaskMonitorSort.State => StateColumn,
			TaskMonitorSort.Core => CoreColumn,
			TaskMonitorSort.Priority => PriorityColumn,
			_ => NameColumn
		};
		var selectedWidth = Sort switch
		{
			TaskMonitorSort.ThreadId => 16,
			TaskMonitorSort.Cpu => 40,
			TaskMonitorSort.Time => 64,
			TaskMonitorSort.State => 40,
			TaskMonitorSort.Core => 32,
			TaskMonitorSort.Priority => 64,
			_ => 32
		};
		surface.Fill(selectedX, HeaderY + 17, selectedWidth, 1, Accent);

		var footerY = Math.Max(0, height - FooterHeight);
		var visibleRows = Math.Max(1, (footerY - RowY) / RowHeight);
		lastPage = count == 0 ? 0 : (count - 1) / visibleRows;
		page = Math.Min(page, lastPage);
		var start = page * visibleRows;
		var end = Math.Min(count, start + visibleRows);
		for (var index = start; index < end; index++)
		{
			var thread = rows[index];
			var time = metrics.TryGetRunTenths(thread.RunTicks, thread.ProcessorIndex, out var tenths) ? FormatTenths(tenths) : "--";
			DrawRow(surface, glyphs, RowY + (index - start) * RowHeight,
				FormatThreadId(thread.ID), FormatCpu(cpuTenths[index]), time, StatusName(thread.Status),
				thread.ProcessorIndex < 0 ? "-" : thread.ProcessorIndex.ToString(), PriorityName(thread.Priority), FormatThreadName(thread.Name), 0xFFFFFFFF);
		}

		surface.Fill(0, footerY, width, FooterHeight, 0xFF2A2A2A);
		var pages = (page + 1) + "/" + (lastPage + 1);
		var summary = pages + "  " + count + (count == 1 ? " thread" : " threads");
		if (width >= 112)
		{
			Draw(surface, glyphs, 8, footerY + 2, "< Prev", page > 0 ? 0xFFFFFFFF : 0xFF808080);
			Draw(surface, glyphs, width - 56, footerY + 2, "Next >", page < lastPage ? 0xFFFFFFFF : 0xFF808080);
			if (summary.Length * 8 > width - 128)
				summary = pages;
			if (summary.Length * 8 <= width - 112)
				Draw(surface, glyphs, (width - summary.Length * 8) / 2, footerY + 2, summary, 0xFFFFFFFF);
		}
		else if (pages.Length * 8 <= width)
			Draw(surface, glyphs, (width - pages.Length * 8) / 2, footerY + 2, pages, 0xFFFFFFFF);
	}

	private void Capture()
	{
		var processors = Math.Min(Scheduler.ProcessorSlotCount, processorTicks.Length);
		ulong tickDelta = 0;
		for (var index = 0; index < processors; index++)
		{
			var ticks = Scheduler.GetProcessorClockTicks(index);
			if (hasProcessorTicks)
				tickDelta += unchecked(ticks - processorTicks[index]);
			processorTicks[index] = ticks;
		}
		hasProcessorTicks = true;
		var active = Math.Min(Scheduler.CaptureActiveThreads(capture), capture.Length);
		AddSample(capture, FilterIdleThreads(capture, active, Scheduler.ProcessorSlotCount), tickDelta);
	}

	/// <summary>
	/// Replaces the rows with non-idle snapshots. CPU usage is each thread's running-tick delta divided by
	/// the timer ticks of all processors during the same interval; zero <paramref name="tickDelta"/> means unknown.
	/// </summary>
	internal void AddSample(ThreadSnapshot[] snapshots, int snapshotCount, ulong tickDelta)
	{
		var previous = sampleNumber;
		sampleNumber = unchecked(sampleNumber + 1);
		if (sampleNumber == 0)
		{
			Array.Clear(previousSample, 0, previousSample.Length);
			sampleNumber = 1;
			previous = uint.MaxValue;
		}
		count = 0;
		for (var index = 0; index < snapshotCount && count < rows.Length; index++)
		{
			var thread = snapshots[index];
			var slot = (int)thread.Index;
			var cpu = -1;
			if (slot >= 0 && slot < previousIds.Length)
			{
				if (tickDelta != 0 && previous != 0 && previousSample[slot] == previous && previousIds[slot] == thread.ID)
					cpu = (int)Math.Min(1000UL, (ulong)unchecked(thread.RunTicks - previousRunTicks[slot]) * 1000UL / tickDelta);
				previousSample[slot] = sampleNumber;
				previousIds[slot] = thread.ID;
				previousRunTicks[slot] = thread.RunTicks;
			}
			rows[count] = thread;
			cpuTenths[count] = cpu;
			count++;
		}
		SortRows();
	}

	internal void SetSort(TaskMonitorSort sort)
	{
		Sort = sort;
		page = 0;
		SortRows();
	}

	private void SortRows()
	{
		for (var index = 1; index < count; index++)
		{
			var row = rows[index];
			var cpu = cpuTenths[index];
			var position = index - 1;
			while (position >= 0 && Compare(row, cpu, rows[position], cpuTenths[position]) < 0)
			{
				rows[position + 1] = rows[position];
				cpuTenths[position + 1] = cpuTenths[position];
				position--;
			}
			rows[position + 1] = row;
			cpuTenths[position + 1] = cpu;
		}
	}

	private int Compare(ThreadSnapshot a, int cpuA, ThreadSnapshot b, int cpuB)
	{
		var result = Sort switch
		{
			TaskMonitorSort.Cpu => cpuB.CompareTo(cpuA),
			TaskMonitorSort.Time => CompareRunTime(a, b),
			TaskMonitorSort.State => CompareNames(StatusName(a.Status), StatusName(b.Status)),
			TaskMonitorSort.Core => a.ProcessorIndex.CompareTo(b.ProcessorIndex),
			TaskMonitorSort.Priority => ((int)b.Priority).CompareTo((int)a.Priority),
			TaskMonitorSort.Name => CompareNames(FormatThreadName(a.Name), FormatThreadName(b.Name)),
			_ => 0
		};
		return result != 0 ? result : a.ID.CompareTo(b.ID);
	}

	private int CompareRunTime(ThreadSnapshot a, ThreadSnapshot b)
	{
		var availableA = metrics.TryGetRunTenths(a.RunTicks, a.ProcessorIndex, out var timeA);
		var availableB = metrics.TryGetRunTenths(b.RunTicks, b.ProcessorIndex, out var timeB);
		if (availableA != availableB)
			return availableA ? -1 : 1;
		return availableA ? timeB.CompareTo(timeA) : 0;
	}

	internal static int CompareNames(string a, string b)
	{
		var length = Math.Min(a.Length, b.Length);
		for (var index = 0; index < length; index++)
		{
			var x = ToUpper(a[index]);
			var y = ToUpper(b[index]);
			if (x != y)
				return x < y ? -1 : 1;
		}
		return a.Length.CompareTo(b.Length);
	}

	private static char ToUpper(char value) => value >= 'a' && value <= 'z' ? (char)(value - 32) : value;

	internal static string FormatCpu(int tenths) => tenths < 0 ? "--" : FormatTenths((ulong)tenths);

	internal static string FormatTenths(ulong tenths) => (tenths / 10) + "." + (tenths % 10);

	public void Click(int x, int y)
	{
		if (x < 0 || x >= width || y < 0 || y >= height)
			return;
		if (y >= Math.Max(0, height - FooterHeight))
		{
			if (width >= 112 && x < 56 && page > 0)
				page--;
			else if (width >= 112 && x >= width - 56 && page < lastPage)
				page++;
		}
		else if (y >= HeaderY && y < HeaderY + RowHeight)
		{
			if (x >= NameColumn)
				SetSort(TaskMonitorSort.Name);
			else if (x >= PriorityColumn)
				SetSort(TaskMonitorSort.Priority);
			else if (x >= CoreColumn)
				SetSort(TaskMonitorSort.Core);
			else if (x >= StateColumn)
				SetSort(TaskMonitorSort.State);
			else if (x >= TimeColumn)
				SetSort(TaskMonitorSort.Time);
			else if (x >= CpuColumn)
				SetSort(TaskMonitorSort.Cpu);
			else if (x >= IdColumn)
				SetSort(TaskMonitorSort.ThreadId);
		}
	}

	public void KeyPressed(Key key)
	{
		if (key == null)
			return;
		switch (key.Character)
		{
			case 'c': case 'C': SetSort(TaskMonitorSort.Cpu); return;
			case 'n': case 'N': SetSort(TaskMonitorSort.Name); return;
			case 'i': case 'I': SetSort(TaskMonitorSort.ThreadId); return;
		}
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

	private static void DrawRow(Surface surface, GlyphCache glyphs, int y,
		string id, string cpu, string time, string state, string core, string priority, string name, uint color)
	{
		Draw(surface, glyphs, IdColumn, y, id, color);
		Draw(surface, glyphs, CpuColumn, y, cpu, color);
		Draw(surface, glyphs, TimeColumn, y, time, color);
		Draw(surface, glyphs, StateColumn, y, state, color);
		Draw(surface, glyphs, CoreColumn, y, core, color);
		Draw(surface, glyphs, PriorityColumn, y, priority, color);
		Draw(surface, glyphs, NameColumn, y, name, color);
	}

	internal static string PriorityName(SchedulerPriority priority) => priority switch
	{
		SchedulerPriority.Low => "Low",
		SchedulerPriority.Medium => "Med",
		SchedulerPriority.High => "High",
		_ => "?"
	};

	private static string StatusName(ThreadStatus status) => status switch
	{
		ThreadStatus.Running => "Running",
		ThreadStatus.Sleeping => "Sleeping",
		ThreadStatus.Terminating => "Terminating",
		_ => "Unknown"
	};

	private static void Draw(Surface surface, GlyphCache glyphs, int x, int y, string text, uint color)
	{
		BitmapText.Draw(surface, glyphs, text, x, y, color, new Rectangle(0, 0, surface.Width, surface.Height));
	}
}
