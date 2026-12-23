// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Mosa.Windows.Graphics;

namespace Mosa.UnitTests;

public static class WindowsRasterFontTests
{
	[MosaUnitTest]
	public static bool MeasureAndDraw()
	{
		var glyphs = new[]
		{
			new RasterGlyph('?', 1, 1, 0, 1, 2, new byte[] { 255 }),
			new RasterGlyph('A', 2, 1, 0, 1, 3, new byte[] { 255, 128 }),
			new RasterGlyph('V', 1, 1, 1, 1, 2, new byte[] { 255 })
		};
		var font = new RasterFont("Test", 12, 400, 9, 3, 0, glyphs, new[] { new KerningPair('A', 'V', -1) }, '?');
		var surface = new Surface(8, 3, 11);
		surface.Fill(0, 0, 8, 3, 0xFF0000FF);
		font.Draw(surface, "AV", 4, 2, 0xFFFF0000, new Rectangle(2, 0, 3, 3), TextAlignment.Center);
		return font.Measure("AV") == 4 && font.Measure("AV", 2) == 6
			&& surface.GetPixel(2, 1) == 0xFFFF0000
			&& surface.GetPixel(3, 1) == 0xFF80007F
			&& surface.GetPixel(5, 1) == 0xFF0000FF;
	}
}
