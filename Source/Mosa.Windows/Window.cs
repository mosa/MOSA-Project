// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>A client surface positioned in desktop coordinates.</summary>
public sealed class Window
{
	public string Title { get; }
	public Surface Client { get; internal set; }
	public int X { get; internal set; }
	public int Y { get; internal set; }
	public bool Visible { get; internal set; }
	public bool IsMinimized { get; internal set; }
	public bool IsMaximized { get; internal set; }
	public bool IsFocused { get; internal set; }
	public WindowLayer Layer { get; }
	public bool AcceptsInput { get; }
	internal bool IgnoreTransparentPixels { get; set; }
	internal int ShadowBorderWidth { get; set; }
	internal int ShadowWidth { get; set; }
	internal int ShadowHeight { get; set; }
	internal Rectangle RestoreBounds { get; set; }

	public Window(string title, int x, int y, int width, int height, WindowLayer layer = WindowLayer.Normal, bool acceptsInput = true)
	{
		Title = title ?? throw new ArgumentNullException(nameof(title));
		if (layer < WindowLayer.Normal || layer > WindowLayer.Cursor)
			throw new ArgumentOutOfRangeException(nameof(layer));
		X = x;
		Y = y;
		Layer = layer;
		AcceptsInput = acceptsInput;
		Client = new Surface(width, height, width);
		Visible = true;
	}
}
