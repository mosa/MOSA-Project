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

	[MosaUnitTest]
	public static bool BundledTaskbarFont()
	{
		var font = InterTaskbarFont.Create(14, 400);
		return font.Family == "Inter" && font.PixelSize == 14 && font.GetGlyph('0').Width == 9
			&& font.GetGlyph(0x2603).CodePoint == '?';
	}

	[MosaUnitTest]
	public static bool BundledWallpaperFont()
	{
		var font = InterWallpaperFont.Create(32, 700);
		return font.Family == "Inter" && font.PixelSize == 32 && font.GetGlyph('M').Width > 0
			&& font.Measure("MOSA") > 0;
	}

	[MosaUnitTest(14, 400)]
	[MosaUnitTest(16, 400)]
	[MosaUnitTest(14, 700)]
	[MosaUnitTest(16, 700)]
	public static int BundledCodeFont(int size, int weight)
	{
		var font = MosaCodeFont.Create(size, weight);
		return font.Measure("if (x != 0) return;") + font.GetGlyph('M').Height + font.Ascent + font.Descent;
	}
}
