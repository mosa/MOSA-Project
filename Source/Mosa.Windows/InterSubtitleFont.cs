// Copyright (c) MOSA Project. Licensed under the New BSD License.
// Glyph data is derived from licensed font software; see the accompanying license.
using System;
using Mosa.Windows.Graphics;

namespace Mosa.Windows;

public static class @InterSubtitleFont
{
	public static RasterFont Create(int size, int weight)
	{
		if (size == 6 && weight == 400) return PackedRasterFont.Load(FontResources.InterSubtitleFont_6_400(), "Inter");
		if (size == 8 && weight == 400) return PackedRasterFont.Load(FontResources.InterSubtitleFont_8_400(), "Inter");
		if (size == 12 && weight == 400) return PackedRasterFont.Load(FontResources.InterSubtitleFont_12_400(), "Inter");
		if (size == 18 && weight == 400) return PackedRasterFont.Load(FontResources.InterSubtitleFont_18_400(), "Inter");
		if (size == 32 && weight == 400) return PackedRasterFont.Load(FontResources.InterSubtitleFont_32_400(), "Inter");
		if (size == 56 && weight == 400) return PackedRasterFont.Load(FontResources.InterSubtitleFont_56_400(), "Inter");
		if (size == 96 && weight == 400) return PackedRasterFont.Load(FontResources.InterSubtitleFont_96_400(), "Inter");
		if (size == 6 && weight == 700) return PackedRasterFont.Load(FontResources.InterSubtitleFont_6_700(), "Inter");
		if (size == 8 && weight == 700) return PackedRasterFont.Load(FontResources.InterSubtitleFont_8_700(), "Inter");
		if (size == 12 && weight == 700) return PackedRasterFont.Load(FontResources.InterSubtitleFont_12_700(), "Inter");
		if (size == 18 && weight == 700) return PackedRasterFont.Load(FontResources.InterSubtitleFont_18_700(), "Inter");
		if (size == 32 && weight == 700) return PackedRasterFont.Load(FontResources.InterSubtitleFont_32_700(), "Inter");
		if (size == 56 && weight == 700) return PackedRasterFont.Load(FontResources.InterSubtitleFont_56_700(), "Inter");
		if (size == 96 && weight == 700) return PackedRasterFont.Load(FontResources.InterSubtitleFont_96_700(), "Inter");
		throw new ArgumentOutOfRangeException();
	}
}
