// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;

namespace Mosa.UnitTests;

public static class WindowsWallpaperTests
{
	[MosaUnitTest]
	public static bool BundledFont()
	{
		var font = InterWallpaperFont.Create(18, 400);
		return font.Measure("MOSA Project") > 0 && font.GetGlyph('M').Width > 0
			&& font.GetGlyph('?').Height > 0 && font.GetGlyph(' ').Advance > 0;
	}

	[MosaUnitTest(18, 400)]
	[MosaUnitTest(32, 400)]
	[MosaUnitTest(56, 400)]
	[MosaUnitTest(96, 400)]
	[MosaUnitTest(160, 400)]
	[MosaUnitTest(18, 700)]
	[MosaUnitTest(32, 700)]
	[MosaUnitTest(56, 700)]
	[MosaUnitTest(96, 700)]
	[MosaUnitTest(160, 700)]
	public static int FontMetrics(int size, int weight)
	{
		var font = InterWallpaperFont.Create(size, weight);
		return font.Measure("MOSA Project") + font.GetGlyph('M').Height + font.Ascent + font.Descent;
	}

	[MosaUnitTest]
	public static uint RenderSample()
	{
		var surface = new Surface(80, 45, 83);
		MosaWallpaperRenderer.Render(surface);
		return surface.GetPixel(40, 35);
	}

	[MosaUnitTest]
	public static uint RenderArm32QuickSample()
	{
		var surface = new Surface(32, 18, 35);
		MosaWallpaperRenderer.Render(surface);
		var hash = 2166136261u;

		for (var y = 0; y < 18; y++)
			for (var x = 0; x < 32; x++)
				hash = unchecked((hash ^ surface.GetPixel(x, y)) * 16777619u);

		return hash;
	}

	[MosaUnitTest(TimeoutMilliseconds = 180000)]
	public static uint RenderDesktopSize()
	{
		var surface = new Surface(640, 480, 640);
		MosaWallpaperRenderer.Render(surface);
		return surface.GetPixel(320, 365);
	}

	[MosaUnitTest]
	public static uint RenderBottomFade()
	{
		var surface = new Surface(320, 240, 324);
		MosaWallpaperRenderer.Render(surface);
		return surface.GetPixel(160, 235);
	}
}
