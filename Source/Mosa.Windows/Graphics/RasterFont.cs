// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>One antialiased glyph at a specific raster size.</summary>
public sealed class RasterGlyph
{
	private readonly byte[] coverage;
	public int CodePoint { get; }
	public int Width { get; }
	public int Height { get; }
	public int BearingX { get; }
	public int BearingY { get; }
	public int Advance { get; }

	/// <param name="bearingY">Distance from baseline to the top of the bitmap, positive upwards.</param>
	public RasterGlyph(int codePoint, int width, int height, int bearingX, int bearingY, int advance, byte[] coverage)
	{
		if (codePoint < 0 || codePoint > 0x10FFFF || (codePoint >= 0xD800 && codePoint <= 0xDFFF))
			throw new ArgumentOutOfRangeException(nameof(codePoint));
		if (width < 0 || height < 0 || (long)width * height > int.MaxValue || advance < 0)
			throw new ArgumentOutOfRangeException();
		if (coverage == null)
			throw new ArgumentNullException(nameof(coverage));
		if (coverage.Length != width * height)
			throw new ArgumentException("Glyph coverage must match its dimensions.", nameof(coverage));
		CodePoint = codePoint;
		Width = width;
		Height = height;
		BearingX = bearingX;
		BearingY = bearingY;
		Advance = advance;
		this.coverage = new byte[coverage.Length];
		for (var i = 0; i < coverage.Length; i++)
			this.coverage[i] = coverage[i];
	}

	internal byte GetCoverage(int x, int y) => coverage[y * Width + x];
}

/// <summary>Kerning adjustment in pixels between two Unicode scalar values.</summary>
public readonly struct KerningPair
{
	public int Left { get; }
	public int Right { get; }
	public int Adjustment { get; }

	public KerningPair(int left, int right, int adjustment)
	{
		Left = left;
		Right = right;
		Adjustment = adjustment;
	}
}

public enum TextAlignment
{
	Left,
	Center,
	Right
}

/// <summary>Immutable proportional glyph masks and layout metrics for one font size and weight.</summary>
public sealed class RasterFont
{
	private readonly RasterGlyph[] glyphs;
	private readonly KerningPair[] kerning;
	private readonly RasterGlyph fallback;
	public string Family { get; }
	public int PixelSize { get; }
	public int Weight { get; }
	public int Ascent { get; }
	public int Descent { get; }
	public int LineGap { get; }

	/// <remarks>Glyphs and kerning pairs must be sorted by code point and by (left, right), respectively.</remarks>
	public RasterFont(string family, int pixelSize, int weight, int ascent, int descent, int lineGap,
		RasterGlyph[] glyphs, KerningPair[] kerning, int fallbackCodePoint)
	{
		if (family == null) throw new ArgumentNullException(nameof(family));
		if (glyphs == null) throw new ArgumentNullException(nameof(glyphs));
		if (kerning == null) throw new ArgumentNullException(nameof(kerning));
		if (family.Length == 0 || pixelSize <= 0 || weight <= 0 || ascent < 0 || descent < 0 || lineGap < 0)
			throw new ArgumentOutOfRangeException();
		Family = family;
		PixelSize = pixelSize;
		Weight = weight;
		Ascent = ascent;
		Descent = descent;
		LineGap = lineGap;
		this.glyphs = new RasterGlyph[glyphs.Length];
		for (var i = 0; i < glyphs.Length; i++)
		{
			if (glyphs[i] == null || (i > 0 && glyphs[i - 1].CodePoint >= glyphs[i].CodePoint))
				throw new ArgumentException("Glyphs must be non-null and strictly sorted.", nameof(glyphs));
			this.glyphs[i] = glyphs[i];
		}
		this.kerning = new KerningPair[kerning.Length];
		for (var i = 0; i < kerning.Length; i++)
		{
			if (i > 0 && Compare(kerning[i - 1].Left, kerning[i - 1].Right, kerning[i].Left, kerning[i].Right) >= 0)
				throw new ArgumentException("Kerning pairs must be strictly sorted.", nameof(kerning));
			this.kerning[i] = kerning[i];
		}
		fallback = FindGlyph(fallbackCodePoint);
		if (fallback == null)
			throw new ArgumentException("The fallback glyph is missing.", nameof(fallbackCodePoint));
	}

	public RasterGlyph GetGlyph(int codePoint) => FindGlyph(codePoint) ?? fallback;

	public int GetKerning(int left, int right)
	{
		var low = 0;
		var high = kerning.Length - 1;
		while (low <= high)
		{
			var middle = low + (high - low) / 2;
			var pair = kerning[middle];
			var comparison = Compare(pair.Left, pair.Right, left, right);
			if (comparison == 0) return pair.Adjustment;
			if (comparison < 0) low = middle + 1; else high = middle - 1;
		}
		return 0;
	}

	/// <summary>Measures the advance of a single line, including kerning and inter-glyph spacing.</summary>
	public int Measure(string text, int letterSpacing = 0)
	{
		if (text == null) throw new ArgumentNullException(nameof(text));
		long position = 0;
		var previous = -1;
		for (var i = 0; i < text.Length; i++)
		{
			var glyph = GetGlyph(ReadCodePoint(text, ref i));
			if (previous >= 0)
				position += (long)letterSpacing + GetKerning(previous, glyph.CodePoint);
			position += glyph.Advance;
			previous = glyph.CodePoint;
		}
		if (position < int.MinValue || position > int.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(text), "Text advance exceeds the supported range.");
		return (int)position;
	}

	/// <summary>Draws a single line using a premultiplied color and a baseline in surface coordinates.</summary>
	public void Draw(Surface surface, string text, int x, int baseline, uint color, Rectangle clip,
		TextAlignment alignment = TextAlignment.Left, int letterSpacing = 0)
	{
		if (surface == null) throw new ArgumentNullException(nameof(surface));
		if (text == null) throw new ArgumentNullException(nameof(text));
		if (alignment != TextAlignment.Left && alignment != TextAlignment.Center && alignment != TextAlignment.Right)
			throw new ArgumentOutOfRangeException(nameof(alignment));
		_ = new Paint(color);
		var width = Measure(text, letterSpacing);
		long position = (long)x - (alignment == TextAlignment.Center ? width / 2 : alignment == TextAlignment.Right ? width : 0);
		clip = clip.Intersect(new Rectangle(0, 0, surface.Width, surface.Height));
		var right = (long)clip.X + clip.Width;
		var bottom = (long)clip.Y + clip.Height;
		var previous = -1;
		for (var i = 0; i < text.Length; i++)
		{
			var glyph = GetGlyph(ReadCodePoint(text, ref i));
			if (previous >= 0)
				position += (long)letterSpacing + GetKerning(previous, glyph.CodePoint);
			var left = position + glyph.BearingX;
			var top = (long)baseline - glyph.BearingY;
			var firstX = (int)Math.Max(0L, Math.Min((long)glyph.Width, (long)clip.X - left));
			var lastX = (int)Math.Max(0L, Math.Min((long)glyph.Width, right - left));
			var firstY = (int)Math.Max(0L, Math.Min((long)glyph.Height, (long)clip.Y - top));
			var lastY = (int)Math.Max(0L, Math.Min((long)glyph.Height, bottom - top));
			for (var row = firstY; row < lastY; row++)
				for (var column = firstX; column < lastX; column++)
					surface.BlendPixelCoverage((int)(left + column), (int)(top + row), color, glyph.GetCoverage(column, row));
			position += glyph.Advance;
			previous = glyph.CodePoint;
		}
	}

	private RasterGlyph FindGlyph(int codePoint)
	{
		var low = 0;
		var high = glyphs.Length - 1;
		while (low <= high)
		{
			var middle = low + (high - low) / 2;
			var glyph = glyphs[middle];
			if (glyph.CodePoint == codePoint) return glyph;
			if (glyph.CodePoint < codePoint) low = middle + 1; else high = middle - 1;
		}
		return null;
	}

	private static int Compare(int leftA, int rightA, int leftB, int rightB) =>
		leftA < leftB ? -1 : leftA > leftB ? 1 : rightA < rightB ? -1 : rightA > rightB ? 1 : 0;

	private static int ReadCodePoint(string text, ref int index)
	{
		var first = (int)text[index];
		if (first >= 0xD800 && first <= 0xDBFF && index + 1 < text.Length)
		{
			var second = (int)text[index + 1];
			if (second >= 0xDC00 && second <= 0xDFFF)
			{
				index++;
				return 0x10000 + ((first - 0xD800) << 10) + second - 0xDC00;
			}
		}
		return first;
	}
}
