// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

internal static class PackedRasterFont
{
	public static RasterFont Load(byte[] data, string family)
	{
		if (data == null) throw new ArgumentNullException(nameof(data));
		if (family == null) throw new ArgumentNullException(nameof(family));
		var reader = new Reader(data);
		if (reader.ReadByte() != 'M' || reader.ReadByte() != 'R' || reader.ReadByte() != 'F' || reader.ReadByte() != '1')
			throw new ArgumentException("Invalid raster font header.", nameof(data));
		var familyLength = reader.ReadInt32();
		var size = reader.ReadInt32();
		var weight = reader.ReadInt32();
		var ascent = reader.ReadInt32();
		var descent = reader.ReadInt32();
		var lineGap = reader.ReadInt32();
		var glyphCount = reader.ReadInt32();
		var kerningCount = reader.ReadInt32();
		if (familyLength <= 0 || familyLength > reader.Remaining || glyphCount <= 0 || glyphCount > reader.Remaining / 24 || kerningCount < 0 || kerningCount > reader.Remaining / 12)
			throw new ArgumentException("Invalid raster font counts.", nameof(data));
		if (familyLength != family.Length) throw new ArgumentException("Invalid raster font family.", nameof(data));
		for (var i = 0; i < familyLength; i++)
		{
			if (reader.ReadByte() != family[i]) throw new ArgumentException("Invalid raster font family.", nameof(data));
		}
		var glyphs = new RasterGlyph[glyphCount];
		for (var i = 0; i < glyphs.Length; i++)
		{
			var codePoint = reader.ReadInt32();
			var width = reader.ReadInt32();
			var height = reader.ReadInt32();
			var bearingX = reader.ReadInt32();
			var bearingY = reader.ReadInt32();
			var advance = reader.ReadInt32();
			if (width < 0 || height < 0 || (long)width * height > reader.Remaining)
				throw new ArgumentException("Invalid glyph dimensions.", nameof(data));
			var coverage = new byte[width * height];
			for (var j = 0; j < coverage.Length; j++) coverage[j] = reader.ReadByte();
			glyphs[i] = new RasterGlyph(codePoint, width, height, bearingX, bearingY, advance, coverage);
		}
		if (kerningCount > reader.Remaining / 12) throw new ArgumentException("Truncated kerning data.", nameof(data));
		var kerning = new KerningPair[kerningCount];
		for (var i = 0; i < kerning.Length; i++)
			kerning[i] = new KerningPair(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
		if (reader.Remaining != 0) throw new ArgumentException("Unexpected trailing font data.", nameof(data));
		return new RasterFont(family, size, weight, ascent, descent, lineGap, glyphs, kerning, '?');
	}

	private sealed class Reader
	{
		private readonly byte[] data;
		private int position;
		public int Remaining => data.Length - position;

		public Reader(byte[] data) => this.data = data;

		public byte ReadByte()
		{
			if (position >= data.Length) throw new ArgumentException("Truncated raster font data.");
			return data[position++];
		}

		public int ReadInt32()
		{
			if (Remaining < 4) throw new ArgumentException("Truncated raster font data.");
			var value = data[position] | data[position + 1] << 8 | data[position + 2] << 16 | data[position + 3] << 24;
			position += 4;
			return value;
		}
	}
}
