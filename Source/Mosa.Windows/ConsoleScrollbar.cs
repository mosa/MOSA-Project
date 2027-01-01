// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Scrollable terminal history with a page track and draggable thumb.</summary>
public sealed class ConsoleScrollbar
{
	public const int Width = 16;
	private bool dragging;
	private int offset;
	private Surface previousSurface;
	private Rectangle previousThumb;
	private uint previousColor;

	public Rectangle Thumb(ConsoleSnapshot snapshot, Surface surface)
	{
		var total = snapshot.VisibleRows + snapshot.MaxScrollback;
		var height = Math.Min(surface.Height, Math.Max(16, (int)((long)surface.Height * snapshot.VisibleRows / total)));
		var travel = surface.Height - height;
		var y = snapshot.MaxScrollback == 0 ? 0 : (int)((long)travel * (snapshot.MaxScrollback - snapshot.Scrollback) / snapshot.MaxScrollback);
		return new Rectangle(surface.Width - Width + 3, y, Width - 6, height);
	}

	public Rectangle Draw(ConsoleSnapshot snapshot, Surface surface)
	{
		var thumb = Thumb(snapshot, surface);
		var color = snapshot.MaxScrollback == 0 ? 0xFF34445Au : 0xFF819BBFu;
		if (surface == previousSurface && thumb.Y == previousThumb.Y && thumb.Height == previousThumb.Height && color == previousColor)
			return new Rectangle(0, 0, 0, 0);
		previousSurface = surface;
		previousThumb = thumb;
		previousColor = color;
		surface.Fill(surface.Width - Width, 0, Width, surface.Height, 0xFF172436);
		surface.Fill(thumb.X, thumb.Y, thumb.Width, thumb.Height, color);
		return new Rectangle(surface.Width - Width, 0, Width, surface.Height);
	}

	public bool MouseDown(ConsoleSession session, ConsoleSnapshot snapshot, Surface surface, int x, int y)
	{
		if (x < surface.Width - Width || x >= surface.Width || y < 0 || y >= surface.Height)
			return false;
		var thumb = Thumb(snapshot, surface);
		if (y >= thumb.Y && y < thumb.Y + thumb.Height)
		{
			dragging = true;
			offset = y - thumb.Y;
		}
		else
			session.ScrollBy(y < thumb.Y ? snapshot.VisibleRows - 1 : 1 - snapshot.VisibleRows);
		return true;
	}

	public void MouseMove(ConsoleSession session, ConsoleSnapshot snapshot, Surface surface, int y, bool down)
	{
		if (!down)
			dragging = false;
		else if (dragging)
		{
			var travel = surface.Height - Thumb(snapshot, surface).Height;
			if (travel > 0)
			{
				var position = Math.Max(0, Math.Min(travel, y - offset));
				session.SetScrollback(snapshot.MaxScrollback - (int)((long)position * snapshot.MaxScrollback / travel));
			}
		}
	}
}
