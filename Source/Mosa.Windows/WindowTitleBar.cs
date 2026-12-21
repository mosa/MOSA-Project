// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

[Flags]
public enum WindowControls
{
	None = 0,
	Close = 1,
	Minimize = 2,
	Maximize = 4
}

public enum WindowTitleHit
{
	None,
	Title,
	Close,
	Minimize,
	Maximize
}

/// <summary>Renders and hit-tests fixed-height software window title bars.</summary>
public static class WindowTitleBar
{
	private const int ButtonWidth = 20;

	public static void Draw(ManagedWindow window, GlyphCache glyphs, string title, WindowControls controls)
	{
		if (window == null)
			throw new ArgumentNullException(nameof(window));
		if (glyphs == null)
			throw new ArgumentNullException(nameof(glyphs));
		if (title == null)
			throw new ArgumentNullException(nameof(title));
		var surface = window.TitleBar.Client;
		// Colors are premultiplied for 224/255 opacity.
		surface.Fill(0, 0, surface.Width, surface.Height, window.Client.IsFocused ? 0xE02A4879 : 0xE0313846);
		window.TitleBar.IgnoreTransparentPixels = true;
		var radius = Math.Min(4, Math.Min(surface.Width / 2, surface.Height - 1));
		for (var y = 0; y < radius; y++)
			for (var x = 0; x < radius; x++)
				if ((radius - x) * (radius - x) + (radius - y) * (radius - y) > radius * radius)
				{
					surface.SetPixel(x, y, 0);
					surface.SetPixel(surface.Width - 1 - x, y, 0);
				}
		var right = surface.Width;
		DrawButton(surface, glyphs, controls, WindowControls.Close, "X", ref right);
		DrawButton(surface, glyphs, controls, WindowControls.Maximize, "+", ref right);
		DrawButton(surface, glyphs, controls, WindowControls.Minimize, "-", ref right);
		DrawText(surface, glyphs, title, 4, right);
	}

	public static WindowTitleHit HitTest(ManagedWindow window, WindowControls controls, int x, int y)
	{
		if (window == null)
			throw new ArgumentNullException(nameof(window));
		var surface = window.TitleBar.Client;
		if (x < 0 || y < 0 || x >= surface.Width || y >= surface.Height
			|| (surface.GetPixel(x, y) >> 24) == 0)
			return WindowTitleHit.None;
		var right = surface.Width;
		if (HitButton(controls, WindowControls.Close, x, ref right))
			return WindowTitleHit.Close;
		if (HitButton(controls, WindowControls.Maximize, x, ref right))
			return WindowTitleHit.Maximize;
		if (HitButton(controls, WindowControls.Minimize, x, ref right))
			return WindowTitleHit.Minimize;
		return WindowTitleHit.Title;
	}

	private static void DrawButton(Surface surface, GlyphCache glyphs, WindowControls controls,
		WindowControls control, string text, ref int right)
	{
		if ((controls & control) == 0)
			return;
		var left = Math.Max(0, right - ButtonWidth);
		DrawText(surface, glyphs, text, left + 6, right);
		right = left;
	}

	private static bool HitButton(WindowControls controls, WindowControls control, int x, ref int right)
	{
		if ((controls & control) == 0)
			return false;
		var left = Math.Max(0, right - ButtonWidth);
		var hit = x >= left && x < right;
		right = left;
		return hit;
	}

	private static void DrawText(Surface surface, GlyphCache glyphs, string text, int x, int right)
	{
		BitmapText.Draw(surface, glyphs, text, x, Math.Max(0, (surface.Height - 16) / 2), 0xFFFFFFFF,
			new Rectangle(0, 0, right, surface.Height));
	}
}
