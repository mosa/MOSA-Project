// Copyright (c) MOSA Project. Licensed under the New BSD License.
// Glyph data is derived from licensed font software; see the accompanying license.
using System;
using Mosa.Windows.Graphics;

namespace Mosa.Windows;

public static class MosaCodeFont
{
	public static RasterFont Create(int size, int weight)
	{
		if (size == 14 && weight == 400) return PackedRasterFont.Load(FontResources.MosaCodeFont_14_400(), "MOSA Code");
		if (size == 16 && weight == 400) return PackedRasterFont.Load(FontResources.MosaCodeFont_16_400(), "MOSA Code");
		if (size == 14 && weight == 700) return PackedRasterFont.Load(FontResources.MosaCodeFont_14_700(), "MOSA Code");
		if (size == 16 && weight == 700) return PackedRasterFont.Load(FontResources.MosaCodeFont_16_700(), "MOSA Code");
		throw new ArgumentOutOfRangeException();
	}

}
