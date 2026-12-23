// Copyright (c) MOSA Project. Licensed under the New BSD License.
// Glyph data is derived from licensed font software; see the accompanying license.
using System;
using Mosa.Windows.Graphics;

namespace Mosa.Windows;

public static class InterWallpaperFont
{
	public static RasterFont Create(int size, int weight)
	{
		if (size == 18 && weight == 400) return PackedRasterFont.Load(FontResources.InterWallpaperFont_18_400(), "Inter");
		if (size == 32 && weight == 400) return PackedRasterFont.Load(FontResources.InterWallpaperFont_32_400(), "Inter");
		if (size == 56 && weight == 400) return PackedRasterFont.Load(FontResources.InterWallpaperFont_56_400(), "Inter");
		if (size == 96 && weight == 400) return PackedRasterFont.Load(FontResources.InterWallpaperFont_96_400(), "Inter");
		if (size == 160 && weight == 400) return PackedRasterFont.Load(FontResources.InterWallpaperFont_160_400(), "Inter");
		if (size == 18 && weight == 700) return PackedRasterFont.Load(FontResources.InterWallpaperFont_18_700(), "Inter");
		if (size == 32 && weight == 700) return PackedRasterFont.Load(FontResources.InterWallpaperFont_32_700(), "Inter");
		if (size == 56 && weight == 700) return PackedRasterFont.Load(FontResources.InterWallpaperFont_56_700(), "Inter");
		if (size == 96 && weight == 700) return PackedRasterFont.Load(FontResources.InterWallpaperFont_96_700(), "Inter");
		if (size == 160 && weight == 700) return PackedRasterFont.Load(FontResources.InterWallpaperFont_160_700(), "Inter");
		throw new ArgumentOutOfRangeException();
	}

}
