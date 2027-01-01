// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Clipped drawing of cached 8x16 bitmap glyph masks.</summary>
public static class BitmapText
{
	public static void Draw(Surface surface, GlyphCache glyphs, string text, int x, int y, uint color, Rectangle clip)
	{
		if (surface == null)
			throw new ArgumentNullException(nameof(surface));
		if (glyphs == null)
			throw new ArgumentNullException(nameof(glyphs));
		if (text == null)
			throw new ArgumentNullException(nameof(text));
		clip = clip.Intersect(new Rectangle(0, 0, surface.Width, surface.Height));
		if (clip.IsEmpty)
			return;
		var right = (long)clip.X + clip.Width;
		var bottom = (long)clip.Y + clip.Height;
		for (var i = 0; i < text.Length; i++)
		{
			var left = (long)x + (long)i * 8;
			if (left >= right)
				break;
			if (left + 8 <= clip.X)
				continue;
			for (var row = 0; row < 16; row++)
			{
				var pixelY = (long)y + row;
				if (pixelY < clip.Y || pixelY >= bottom)
					continue;
				var bits = glyphs.GetRow(text[i], row);
				for (var column = 0; column < 8; column++)
				{
					var pixelX = left + column;
					if (pixelX >= clip.X && pixelX < right && (bits & (0x80 >> column)) != 0)
						surface.SetPixel((int)pixelX, (int)pixelY, color);
				}
			}
		}
	}
}
