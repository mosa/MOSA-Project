// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>A bounded, cached start-menu overlay with caller-owned actions.</summary>
public sealed class StartMenu
{
	private const int HeaderHeight = 20;
	private readonly int itemHeight;
	private readonly Compositor compositor;
	private readonly GlyphCache glyphs;
	private readonly string header;
	private readonly string[] entries = new string[16];
	private int count;

	public Window SurfaceWindow { get; }
	public bool Visible => SurfaceWindow.Visible;

	public StartMenu(Compositor compositor, GlyphCache glyphs, string header, int x, int y, int width, int height, int itemHeight = 24)
	{
		this.compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
		this.glyphs = glyphs ?? throw new ArgumentNullException(nameof(glyphs));
		this.header = header ?? throw new ArgumentNullException(nameof(header));
		if (itemHeight < 16)
			throw new ArgumentOutOfRangeException(nameof(itemHeight));
		this.itemHeight = itemHeight;
		SurfaceWindow = new Window("Start", x, y, width, height, WindowLayer.Overlay);
		compositor.Add(SurfaceWindow);
		compositor.SetVisible(SurfaceWindow, false);
	}

	public void Add(string label)
	{
		if (label == null)
			throw new ArgumentNullException(nameof(label));
		if (count == entries.Length)
			throw new InvalidOperationException("Start menu capacity exceeded.");
		entries[count++] = label;
	}

	public void SetVisible(bool visible) => compositor.SetVisible(SurfaceWindow, visible);

	/// <summary>Returns the index of the selected entry at menu-local coordinates, or -1.</summary>
	public int HitTest(int x, int y)
	{
		if (!Visible || x < 0 || x >= SurfaceWindow.Client.Width || y < HeaderHeight || y >= SurfaceWindow.Client.Height)
			return -1;
		var index = (y - HeaderHeight) / itemHeight;
		return index < count ? index : -1;
	}

	public void Redraw()
	{
		var surface = SurfaceWindow.Client;
		surface.Fill(0, 0, surface.Width, surface.Height, 0xFF33435C);
		BitmapText.Draw(surface, glyphs, header, 4, 4, 0xFFFFFFFF, new Rectangle(0, 0, surface.Width, HeaderHeight));
		for (var i = 0; i < count; i++)
		{
			var top = HeaderHeight + i * itemHeight;
			if (top >= surface.Height)
				break;
			BitmapText.Draw(surface, glyphs, entries[i], 4, top + (itemHeight - 16) / 2, 0xFFFFFFFF,
				new Rectangle(0, top, surface.Width, itemHeight));
		}
		compositor.InvalidateClient(SurfaceWindow, new Rectangle(0, 0, surface.Width, surface.Height));
	}
}
