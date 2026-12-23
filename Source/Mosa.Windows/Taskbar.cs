// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows.Graphics;

namespace Mosa.Windows;

/// <summary>A simple overlay taskbar with a start button and managed-window indicators.</summary>
public sealed class Taskbar
{
	private const int StartWidth = 60;
	private const int FirstEntry = 64;
	private const int StatusWidth = 72;
	private const int ClockWidth = 48;
	private readonly Compositor compositor;
	private readonly GlyphCache glyphs;
	private readonly Entry[] entries = new Entry[32];
	private int count;
	private string status;
	private bool showCpu;
	private int? cpuPercent;
	private RasterFont cpuFont;
	private int clockMinute = -1;
	private string clockText;

	private struct Entry
	{
		public ManagedWindow Window;
		public string Label;
		public int Width;
		public bool Visible;
		public bool Pinned;
		public bool CenterLabel;
	}

	public Window SurfaceWindow { get; }

	public Taskbar(Compositor compositor, GlyphCache glyphs, int x, int y, int width, int height)
	{
		this.compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
		this.glyphs = glyphs ?? throw new ArgumentNullException(nameof(glyphs));
		SurfaceWindow = new Window("Taskbar", x, y, width, height, WindowLayer.Overlay);
		compositor.Add(SurfaceWindow);
	}

	public void Add(ManagedWindow window, string label, int width, bool visible = true, bool pinned = false, bool centerLabel = false)
	{
		if (window == null)
			throw new ArgumentNullException(nameof(window));
		if (label == null)
			throw new ArgumentNullException(nameof(label));
		if (width <= 0)
			throw new ArgumentOutOfRangeException(nameof(width));
		if (count == entries.Length)
			throw new InvalidOperationException("Taskbar capacity exceeded.");
		long total = FirstEntry + (long)width;
		for (var i = 0; i < count; i++)
		{
			if (entries[i].Window == window)
				throw new ArgumentException("Window is already on the taskbar.", nameof(window));
			total += entries[i].Width;
		}
		if (total > int.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(width));
		entries[count++] = new Entry { Window = window, Label = label, Width = width, Visible = visible, Pinned = pinned, CenterLabel = centerLabel };
	}

	public void SetEntryVisible(ManagedWindow window, bool visible) => entries[IndexOf(window)].Visible = visible;

	/// <summary>Sets or clears the optional status text at the right edge.</summary>
	public void SetStatus(string text)
	{
		if (!showCpu && status == text)
			return;
		showCpu = false;
		status = text;
		Redraw();
	}

	/// <summary>Shows a graphical CPU meter; null means the sample is unavailable.</summary>
	public void SetCpuUsage(int? percent)
	{
		if (percent.HasValue && (percent.Value < 0 || percent.Value > 100))
			throw new ArgumentOutOfRangeException(nameof(percent));
		if (showCpu && cpuPercent == percent)
			return;
		showCpu = true;
		cpuPercent = percent;
		Redraw();
	}

	/// <summary>Shows the system time in 24-hour HH:mm format, independently of the CPU meter.</summary>
	public void SetClock(int hour, int minute)
	{
		if (hour < 0 || hour > 23)
			throw new ArgumentOutOfRangeException(nameof(hour));
		if (minute < 0 || minute > 59)
			throw new ArgumentOutOfRangeException(nameof(minute));
		var value = hour * 60 + minute;
		if (clockMinute == value)
			return;
		clockMinute = value;
		clockText = (hour < 10 ? "0" : "") + hour + ":" + (minute < 10 ? "0" : "") + minute;
		Redraw();
	}

	public void Remove(ManagedWindow window)
	{
		var index = IndexOf(window);
		for (var i = index; i < count - 1; i++)
			entries[i] = entries[i + 1];
		entries[--count] = default;
	}

	public bool IsStartButton(int x, int y) => x >= 0 && x < StartWidth
		&& x < SurfaceWindow.Client.Width && y >= 0 && y < SurfaceWindow.Client.Height;

	/// <summary>Returns the window at taskbar-local coordinates, or null.</summary>
	public ManagedWindow HitWindow(int x, int y)
	{
		var surface = SurfaceWindow.Client;
		if (x < 0 || x >= surface.Width || y < 0 || y >= surface.Height)
			return null;
		var limit = EntryLimit();
		var left = FirstEntry;
		var pinnedLeft = PinnedStart(limit);
		for (var i = 0; i < count; i++)
		{
			if (!entries[i].Visible)
				continue;
			var width = Math.Min(limit, entries[i].Width);
			var start = entries[i].Pinned ? pinnedLeft : left;
			if (x >= start && x < start + width)
				return entries[i].Window;
			if (entries[i].Pinned)
				pinnedLeft += width;
			else
				left += width;
		}
		return null;
	}

	private int ReservedStatusWidth
	{
		get
		{
			var requested = (showCpu ? 48 : status != null ? StatusWidth : 0) + (clockText != null ? ClockWidth : 0);
			var visible = 0;
			for (var i = 0; i < count; i++)
				if (entries[i].Visible)
					visible++;
			return Math.Min(requested, Math.Max(0, SurfaceWindow.Client.Width - FirstEntry - visible));
		}
	}

	private int PinnedStart(int limit)
	{
		var left = SurfaceWindow.Client.Width - ReservedStatusWidth;
		for (var i = 0; i < count; i++)
			if (entries[i].Visible && entries[i].Pinned)
				left -= Math.Min(limit, entries[i].Width);
		return left;
	}

	private int EntryLimit()
	{
		var visible = 0;
		var total = FirstEntry;
		for (var i = 0; i < count; i++)
			if (entries[i].Visible)
			{
				visible++;
				total += entries[i].Width;
			}
		var width = SurfaceWindow.Client.Width - ReservedStatusWidth;
		return total <= width || visible == 0 ? int.MaxValue : Math.Max(1, (width - FirstEntry) / visible);
	}

	private static void Chip(Surface surface, int left, int width, uint color)
	{
		for (var y = 4; y < surface.Height - 4; y++)
		{
			var edge = Math.Min(y - 4, surface.Height - 5 - y);
			var inset = edge == 0 ? 4 : edge == 1 ? 2 : edge < 4 ? 1 : 0;
			surface.Fill(left + inset, y, width - inset * 2, 1, color);
		}
	}

	/// <summary>Rebuilds the cached taskbar and invalidates it for composition.</summary>
	public void Redraw()
	{
		var surface = SurfaceWindow.Client;
		var middle = surface.Height / 2;
		var bounds = new Rectangle(0, 0, surface.Width, surface.Height);
		surface.Fill(0, 0, surface.Width, surface.Height, 0xFF111A2D);
		surface.Fill(0, 0, surface.Width, 1, 0xFF41516C);
		Chip(surface, 4, 56, 0xFF334577);
		BitmapText.Draw(surface, glyphs, "Start", 12, middle - 8, 0xFFFFFFFF, bounds);
		var limit = EntryLimit();
		var left = FirstEntry;
		var pinnedLeft = PinnedStart(limit);
		for (var i = 0; i < count; i++)
		{
			var entry = entries[i];
			if (!entry.Visible)
				continue;
			var width = Math.Min(limit, entry.Width);
			var start = entry.Pinned ? pinnedLeft : left;
			if (entry.Pinned)
				pinnedLeft += width;
			else
				left += width;
			if (start >= surface.Width)
				continue;
			var focused = entry.Window.Client.IsFocused;
			var minimized = entry.Window.Client.IsMinimized;
			Chip(surface, start + 2, width - 4, focused ? 0xFF30528A : 0xFF202E46);
			var padding = width < 32 ? 4 : 9;
			if (entry.CenterLabel && entry.Label.Length <= Math.Max(0, width - 4) / 8)
				padding = (width - entry.Label.Length * 8) / 2;
			BitmapText.Draw(surface, glyphs, entry.Label, start + padding, middle - 8,
				minimized ? 0xFF91A3BF : 0xFFF5F9FF, new Rectangle(start, 0, Math.Max(0, width - 2), surface.Height));
			var line = Math.Min(width - 6, focused ? 28 : 8);
			if (entry.Window.Client.Visible && !minimized && line > 0)
				surface.Fill(start + (width - line) / 2, surface.Height - 5, line, 2, focused ? 0xFF58DEFF : 0xFF829BC2);
		}
		var reservedWidth = ReservedStatusWidth;
		var clockWidth = clockText != null ? Math.Min(ClockWidth, reservedWidth) : 0;
		var statusWidth = reservedWidth - clockWidth;
		if (statusWidth != 0)
		{
			var statusLeft = surface.Width - reservedWidth;
			if (showCpu)
				DrawCpuMeter(surface, statusLeft, statusWidth);
			else
				BitmapText.Draw(surface, glyphs, status, statusLeft + 4, middle - 8, 0xFFF5F9FF,
					new Rectangle(statusLeft, 0, statusWidth, surface.Height));
		}
		if (clockWidth != 0)
		{
			var clockLeft = surface.Width - clockWidth;
			BitmapText.Draw(surface, glyphs, clockText, clockLeft + 4, middle - 8, 0xFFF5F9FF,
				new Rectangle(clockLeft, 0, clockWidth, surface.Height));
		}
		compositor.InvalidateClient(SurfaceWindow, bounds);
	}

	private void DrawCpuMeter(Surface surface, int left, int width)
	{
		if (width < 8 || surface.Height < 12)
			return;
		var top = 4;
		var height = surface.Height - 8;
		surface.Fill(left + 3, top, width - 6, height, 0xFF52647A);
		surface.Fill(left + 4, top + 1, width - 8, height - 2, 0xFF182638);
		var filled = cpuPercent.HasValue ? (height - 2) * cpuPercent.Value / 100 : 0;
		surface.Fill(left + 4, top + height - 1 - filled, width - 8, filled, 0xFF35D06F);
		var text = cpuPercent.HasValue ? cpuPercent.Value + "%" : "--";
		cpuFont ??= InterTaskbarFont.Create(14, 400);
		var textWidth = cpuFont.Measure(text);
		if (textWidth > width - 8)
			return;
		var x = left + (width - textWidth) / 2;
		var baseline = (surface.Height + cpuFont.GetGlyph('0').BearingY) / 2;
		var clip = new Rectangle(left + 4, top + 1, width - 8, height - 2);
		cpuFont.Draw(surface, text, x + 1, baseline + 1, 0xFF101820, clip);
		cpuFont.Draw(surface, text, x, baseline, 0xFFFFFFFF, clip);
	}

	private int IndexOf(ManagedWindow window)
	{
		for (var i = 0; i < count; i++)
			if (entries[i].Window == window)
				return i;
		throw new ArgumentException("Window is not on the taskbar.", nameof(window));
	}
}
