// Copyright (c) MOSA Project. Licensed under the New BSD License.
// Glyph data is derived from licensed font software; see the accompanying license.
using System;
using Mosa.Windows.Graphics;

namespace Mosa.Windows;

public static class @InterArchitectureFont
{
	public static RasterFont Create(int size, int weight)
	{
		if (size == 43 && weight == 400) return PackedRasterFont.Load(FontResources.InterArchitectureFont_43_400(), "Inter");
		throw new ArgumentOutOfRangeException();
	}
}
