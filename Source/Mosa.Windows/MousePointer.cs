// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows.Graphics;
using GraphicsPath = Mosa.Windows.Graphics.Path;

namespace Mosa.Windows;

/// <summary>Reusable software mouse pointer artwork with a top-left hotspot.</summary>
public static class MousePointer
{
	public static Surface CreateArrow()
	{
		var surface = new Surface(18, 26, 18);
		var canvas = new Canvas(surface, 128);
		var path = new GraphicsPath(128);
		path.MoveTo(0, 0);
		path.LineTo(14, 12.9f);
		path.CubicTo(15, 13.8f, 14.6f, 14, 13.8f, 14);
		path.LineTo(9, 14);
		path.LineTo(12, 20.1f);
		path.CubicTo(12.5f, 21, 12.3f, 21.4f, 11.5f, 21.8f);
		path.LineTo(9.2f, 23);
		path.CubicTo(8.7f, 23.2f, 8.2f, 22.8f, 8, 22.3f);
		path.LineTo(4.5f, 15.5f);
		path.LineTo(0, 20);
		path.Close();
		canvas.FillPath(path, new Paint(0xFF101820));
		path.Clear();
		path.MoveTo(1.5f, 3.5f);
		path.LineTo(11.2f, 12.5f);
		path.LineTo(6.6f, 12.5f);
		path.LineTo(10.5f, 20.3f);
		path.LineTo(9.2f, 21);
		path.LineTo(4.9f, 13);
		path.LineTo(1.5f, 16.4f);
		path.Close();
		canvas.FillPath(path, new Paint(0xFFFFFFFF));
		var pointer = new Surface(surface.Width, surface.Height, surface.Width);
		Lighting.DropShadow(pointer, surface, 0, 0, surface.Width, surface.Height, 1, 1, 0x50000000, 1, 1);
		pointer.Blit(surface, 0, 0, 0, 0, surface.Width, surface.Height);
		return pointer;
	}

	/// <summary>Creates a double-headed resize pointer with hotspot at (8, 12).</summary>
	public static Surface CreateResize(bool horizontal, bool vertical)
	{
		if (!horizontal && !vertical)
			throw new System.ArgumentException("A resize direction is required.");
		var surface = new Surface(18, 26, 18);
		var canvas = new Canvas(surface, 32);
		var path = new GraphicsPath(32);
		var dx = horizontal ? 1f : 0f;
		var dy = vertical ? 1f : 0f;
		if (horizontal && vertical)
		{
			dx = 0.7071068f;
			dy = 0.7071068f;
		}
		void DrawArrow(float scale, uint color)
		{
			path.Clear();
			void Point(float along, float across, bool first)
			{
				var x = 8f + scale * (along * dx - across * dy);
				var y = 12f + scale * (along * dy + across * dx);
				if (first) path.MoveTo(x, y); else path.LineTo(x, y);
			}
			Point(-10, 0, true);
			Point(-5, -5, false);
			Point(-5, -2, false);
			Point(5, -2, false);
			Point(5, -5, false);
			Point(10, 0, false);
			Point(5, 5, false);
			Point(5, 2, false);
			Point(-5, 2, false);
			Point(-5, 5, false);
			path.Close();
			canvas.FillPath(path, new Paint(color));
		}
		DrawArrow(0.82f, 0xFF101820);
		DrawArrow(0.57f, 0xFFFFFFFF);
		return surface;
	}
}
