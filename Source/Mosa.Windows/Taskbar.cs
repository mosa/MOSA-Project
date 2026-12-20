// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>A simple overlay taskbar with a start button and managed-window indicators.</summary>
public sealed class Taskbar
{
	private const int StartWidth = 60;
	private const int FirstEntry = 64;
	private readonly Compositor compositor;
	private readonly GlyphCache glyphs;
	private readonly Entry[] entries = new Entry[32];
	private int count;

	private struct Entry
	{
		public ManagedWindow Window;
		public string Label;
		public int Width;
		public bool Visible;
	}

	public Window SurfaceWindow { get; }

	public Taskbar(Compositor compositor, GlyphCache glyphs, int x, int y, int width, int height)
	{
		this.compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
		this.glyphs = glyphs ?? throw new ArgumentNullException(nameof(glyphs));
		SurfaceWindow = new Window("Taskbar", x, y, width, height, WindowLayer.Overlay);
		compositor.Add(SurfaceWindow);
	}

	public void Add(ManagedWindow window, string label, int width, bool visible = true)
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
		entries[count++] = new Entry { Window = window, Label = label, Width = width, Visible = visible };
	}

	public void SetEntryVisible(ManagedWindow window, bool visible) => entries[IndexOf(window)].Visible = visible;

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
		var left = FirstEntry;
		for (var i = 0; i < count; i++)
		{
			if (!entries[i].Visible)
				continue;
			var right = left + entries[i].Width;
			if (x >= left && x < right)
				return entries[i].Window;
			left = right;
		}
		return null;
	}

	/// <summary>Rebuilds the cached taskbar and invalidates it for composition.</summary>
	public void Redraw()
	{
		var surface = SurfaceWindow.Client;
		surface.Fill(0, 0, surface.Width, surface.Height, 0xFF202840);
		BitmapText.Draw(surface, glyphs, "Start", 4, 4, 0xFFFFFFFF, new Rectangle(0, 0, StartWidth, surface.Height));
		var left = FirstEntry;
		for (var i = 0; i < count; i++)
		{
			var entry = entries[i];
			if (!entry.Visible)
				continue;
			if (left < surface.Width)
			{
				if (entry.Window.Client.IsFocused)
					surface.Fill(left, 0, entry.Width, surface.Height, 0xFF30528A);
				if ((long)left + 8 <= int.MaxValue)
					BitmapText.Draw(surface, glyphs, entry.Label, left + 8, 4, 0xFFFFFFFF,
						new Rectangle(left, 0, entry.Width, surface.Height));
			}
			left += entry.Width;
		}
		compositor.InvalidateClient(SurfaceWindow, new Rectangle(0, 0, surface.Width, surface.Height));
	}

	private int IndexOf(ManagedWindow window)
	{
		for (var i = 0; i < count; i++)
			if (entries[i].Window == window)
				return i;
		throw new ArgumentException("Window is not on the taskbar.", nameof(window));
	}
}
