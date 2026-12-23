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
	ThreadId
}

/// <summary>Lists non-idle scheduler threads with per-sample CPU usage and total running time.</summary>
internal sealed class TaskMonitorApp
{
	private const uint Background = 0xFF1B1B1B;
	private const uint Grid = 0xFF343434;
	private const uint Accent = 0xFF16B9E6;
	private const int SortBarY = 24;
	private const int HeaderY = 50;
	private const int RowY = 70;
	private const int RowHeight = 16;
	private const int FooterHeight = 20;
	private const int IdColumn = 12;
	private const int CpuColumn = 92;
	private const int TimeColumn = 148;
	private const int StateColumn = 220;
	private const int CoreColumn = 312;
	private const int NameColumn = 352;
	private const int CpuButtonX = 84;
	private const int CpuButtonWidth = 56;
	private const int NameButtonX = 144;
	private const int NameButtonWidth = 48;
	private const int IdButtonX = 196;
	private const int IdButtonWidth = 80;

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
		metrics.SampleIfDue();
		if (!captured || metrics.SampleCount != lastMetricsSample)
		{
			lastMetricsSample = metrics.SampleCount;
			captured = true;
			Capture();
		}

		surface.Fill(0, 0, width, height, Background);
		Draw(surface, glyphs, 12, 4, "Threads Monitor", 0xFFFFFFFF);
		var summary = count + (count == 1 ? " thread" : " threads");
		Draw(surface, glyphs, Math.Max(12, width - summary.Length * 8 - 12), 4, summary, 0xFFFFFFFF);

		Draw(surface, glyphs, 12, SortBarY + 1, "Sort:", 0xFFE0E0E0);
		SortButton(surface, glyphs, CpuButtonX, CpuButtonWidth, "CPU %", TaskMonitorSort.Cpu);
		SortButton(surface, glyphs, NameButtonX, NameButtonWidth, "Name", TaskMonitorSort.Name);
		SortButton(surface, glyphs, IdButtonX, IdButtonWidth, "Thread ID", TaskMonitorSort.ThreadId);

		DrawRow(surface, glyphs, HeaderY, "Thread ID", "CPU %", "Time (s)", "State", "Core", "Name", 0xFF80C8FF);
		surface.Fill(0, HeaderY + 17, width, 1, Grid);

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
				thread.ID.ToString(), FormatCpu(cpuTenths[index]), time, StatusName(thread.Status),
				thread.ProcessorIndex < 0 ? "-" : thread.ProcessorIndex.ToString(), FormatThreadName(thread.Name), 0xFFFFFFFF);
		}

		surface.Fill(0, footerY, width, FooterHeight, 0xFF2A2A2A);
		Draw(surface, glyphs, 8, footerY + 2, "< Prev", page > 0 ? 0xFFFFFFFF : 0xFF808080);
		Draw(surface, glyphs, Math.Max(72, width / 2 - 32), footerY + 2, (page + 1) + "/" + (lastPage + 1), 0xFFFFFFFF);
		Draw(surface, glyphs, Math.Max(0, width - 56), footerY + 2, "Next >", page < lastPage ? 0xFFFFFFFF : 0xFF808080);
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
			TaskMonitorSort.Name => CompareNames(FormatThreadName(a.Name), FormatThreadName(b.Name)),
			_ => 0
		};
		return result != 0 ? result : a.ID.CompareTo(b.ID);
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
			if (x < 64 && page > 0)
				page--;
			else if (x >= width - 64 && page < lastPage)
				page++;
		}
		else if (y >= SortBarY && y < SortBarY + 18)
		{
			if (x >= CpuButtonX && x < CpuButtonX + CpuButtonWidth)
				SetSort(TaskMonitorSort.Cpu);
			else if (x >= NameButtonX && x < NameButtonX + NameButtonWidth)
				SetSort(TaskMonitorSort.Name);
			else if (x >= IdButtonX && x < IdButtonX + IdButtonWidth)
				SetSort(TaskMonitorSort.ThreadId);
		}
		else if (y >= HeaderY && y < HeaderY + RowHeight)
		{
			if (x >= IdColumn && x < CpuColumn)
				SetSort(TaskMonitorSort.ThreadId);
			else if (x >= CpuColumn && x < TimeColumn)
				SetSort(TaskMonitorSort.Cpu);
			else if (x >= NameColumn)
				SetSort(TaskMonitorSort.Name);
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

	private void SortButton(Surface surface, GlyphCache glyphs, int x, int buttonWidth, string label, TaskMonitorSort sort)
	{
		var selected = Sort == sort;
		surface.Fill(x, SortBarY, buttonWidth, 18, selected ? 0xFF1F4F66 : 0xFF2A2A2A);
		if (selected)
			surface.Fill(x, SortBarY + 16, buttonWidth, 2, Accent);
		Draw(surface, glyphs, x + (buttonWidth - label.Length * 8) / 2, SortBarY + 1, label, selected ? 0xFFFFFFFF : 0xFFC0C0C0);
	}

	private static void DrawRow(Surface surface, GlyphCache glyphs, int y,
		string id, string cpu, string time, string state, string core, string name, uint color)
	{
		Draw(surface, glyphs, IdColumn, y, id, color);
		Draw(surface, glyphs, CpuColumn, y, cpu, color);
		Draw(surface, glyphs, TimeColumn, y, time, color);
		Draw(surface, glyphs, StateColumn, y, state, color);
		Draw(surface, glyphs, CoreColumn, y, core, color);
		Draw(surface, glyphs, NameColumn, y, name, color);
	}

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
