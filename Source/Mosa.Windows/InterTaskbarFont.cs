// Copyright (c) MOSA Project. Licensed under the New BSD License.
// Glyph data is derived from licensed font software; see the accompanying license.
using System;
using Mosa.Windows.Graphics;

namespace Mosa.Windows;

public static class InterTaskbarFont
{
	public static RasterFont Create(int size, int weight)
	{
		if (size == 14 && weight == 400) return PackedRasterFont.Load(FontResources.InterTaskbarFont_14_400(), "Inter");
		throw new ArgumentOutOfRangeException();
	}

}
