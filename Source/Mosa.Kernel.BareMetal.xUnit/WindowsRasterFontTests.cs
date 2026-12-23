// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Mosa.Windows.Graphics;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsRasterFontTests
{
	private static RasterFont CreateFont()
	{
		return new RasterFont("Test", 12, 400, 9, 3, 1, new[]
		{
			new RasterGlyph('?', 1, 1, 0, 1, 2, new byte[] { 255 }),
			new RasterGlyph('A', 2, 1, 0, 1, 3, new byte[] { 255, 128 }),
			new RasterGlyph('V', 1, 1, 1, 1, 2, new byte[] { 255 }),
			new RasterGlyph(0x1F600, 1, 1, 0, 1, 4, new byte[] { 255 })
		}, new[] { new KerningPair('A', 'V', -1) }, '?');
	}

	[Theory]
	[InlineData(14, 400)]
	[InlineData(14, 700)]
	[InlineData(16, 400)]
	[InlineData(16, 700)]
	public void MosaCodeFontHasMonospacedAsciiGlyphs(int size, int weight)
	{
		var font = MosaCodeFont.Create(size, weight);
		Assert.Equal("MOSA Code", font.Family);
		Assert.Equal(size, font.PixelSize);
		Assert.Equal(weight, font.Weight);
		Assert.Equal(font.GetGlyph('M').Advance, font.GetGlyph('i').Advance);
		Assert.True(font.GetGlyph('M').Height > 0);
		Assert.Equal((int)'?', font.GetGlyph(0x2603).CodePoint);
		Assert.True(font.Measure("if (x != 0) return;") > 0);
	}

	[Fact]
	public void MeasuresKerningSpacingFallbackAndUnicodeScalar()
	{
		var font = CreateFont();
		Assert.Equal(4, font.Measure("AV"));
		Assert.Equal(6, font.Measure("AV", 2));
		Assert.Equal(4, font.Measure("\U0001F600"));
		Assert.Equal(2, font.Measure("x"));
		Assert.Equal(0, font.Measure(""));
		Assert.Equal(-1, font.GetKerning('A', 'V'));
		Assert.Equal(0, font.GetKerning('V', 'A'));
	}

	[Fact]
	public void DrawsBaselineAlignmentClippingAndCoverage()
	{
		var surface = new Surface(8, 3, 11);
		surface.Fill(0, 0, 8, 3, 0xFF0000FF);
		var font = CreateFont();
		font.Draw(surface, "AV", 4, 2, 0xFFFF0000, new Rectangle(2, 0, 3, 3), TextAlignment.Center);
		Assert.Equal(0xFFFF0000u, surface.GetPixel(2, 1));
		Assert.Equal(0xFF80007Fu, surface.GetPixel(3, 1));
		Assert.Equal(0xFF0000FFu, surface.GetPixel(4, 1));
		Assert.Equal(0xFF0000FFu, surface.GetPixel(5, 1));
		Assert.Equal(0xFF0000FFu, surface.GetPixel(2, 0));
	}

	[Fact]
	public void FontCopiesResourcesAndValidates()
	{
		var pixels = new byte[] { 128 };
		var glyph = new RasterGlyph('?', 1, 1, 0, 1, 1, pixels);
		pixels[0] = 0;
		var glyphs = new[] { glyph };
		var font = new RasterFont("Test", 12, 400, 9, 3, 0, glyphs, Array.Empty<KerningPair>(), '?');
		glyphs[0] = null;
		var surface = new Surface(1, 1, 1);
		font.Draw(surface, "?", 0, 1, 0xFFFFFFFF, new Rectangle(0, 0, 1, 1));
		Assert.Equal(0x80808080u, surface.GetPixel(0, 0));
		Assert.Throws<ArgumentException>(() => new RasterFont("Test", 12, 400, 9, 3, 0, new[] { glyph, glyph }, Array.Empty<KerningPair>(), '?'));
		Assert.Throws<ArgumentException>(() => new RasterGlyph('A', 2, 1, 0, 1, 1, new byte[1]));
	}
}
