// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Windows;

/// <summary>Provides 8-by-16 monochrome glyph rows, most significant bit first.</summary>
public interface IGlyphSource
{
	byte GetRow(char character, int row);
}
