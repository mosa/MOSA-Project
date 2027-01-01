// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Precomputed masks for the first 256 fixed-width glyphs.</summary>
public sealed class GlyphCache
{
	private readonly byte[] rows = new byte[256 * 16];

	public GlyphCache(IGlyphSource source)
	{
		if (source == null)
			throw new ArgumentNullException(nameof(source));
		for (var character = 0; character < 256; character++)
			for (var row = 0; row < 16; row++)
				rows[character * 16 + row] = source.GetRow((char)character, row);
	}

	public byte GetRow(char character, int row)
	{
		if (row < 0 || row >= 16)
			throw new ArgumentOutOfRangeException(nameof(row));
		return rows[(character < 256 ? character : '?') * 16 + row];
	}
}
