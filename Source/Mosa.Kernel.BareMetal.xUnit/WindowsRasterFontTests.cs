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

	[Theory]
	[InlineData("wallpaper", 18, 400, 0x3D04ADEFu)]
	[InlineData("wallpaper", 32, 400, 0x2C3D49F3u)]
	[InlineData("wallpaper", 56, 400, 0x68090A0Bu)]
	[InlineData("wallpaper", 96, 400, 0x609C641Au)]
	[InlineData("wallpaper", 160, 400, 0x2BCF0AF0u)]
	[InlineData("wallpaper", 18, 700, 0x10BE5A69u)]
	[InlineData("wallpaper", 32, 700, 0x07168001u)]
	[InlineData("wallpaper", 56, 700, 0x8C7728A7u)]
	[InlineData("wallpaper", 96, 700, 0xEDD71FDFu)]
	[InlineData("wallpaper", 160, 700, 0x2B1CFAF4u)]
	[InlineData("taskbar", 14, 400, 0x5D930C4Eu)]
	[InlineData("code", 14, 400, 0x132614F7u)]
	[InlineData("code", 16, 400, 0xD53F1B0Au)]
	[InlineData("code", 14, 700, 0x3ACDF81Du)]
	[InlineData("code", 16, 700, 0xE8B2639Eu)]
	public void BundledGlyphDataMatchesBaseline(string kind, int size, int weight, uint expected)
	{
		var font = kind switch
		{
			"wallpaper" => InterWallpaperFont.Create(size, weight),
			"taskbar" => InterTaskbarFont.Create(size, weight),
			"code" => MosaCodeFont.Create(size, weight),
			_ => throw new ArgumentOutOfRangeException(nameof(kind))
		};
		var characters = kind switch
		{
			"wallpaper" => " ?AEGIMNOPRSTYcejort",
			"taskbar" => "%-0123456789?",
			_ => " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~"
		};
		// FNV-1a-style fingerprints cover the original metrics, coverage bytes, and every kerning pair.
		var hash = 2166136261u;
		static uint Mix(uint hash, int value) => unchecked((hash ^ (uint)value) * 16777619u);
		foreach (var character in characters)
		{
			var glyph = font.GetGlyph(character);
			hash = Mix(hash, glyph.CodePoint);
			hash = Mix(hash, glyph.Width);
			hash = Mix(hash, glyph.Height);
			hash = Mix(hash, glyph.BearingX);
			hash = Mix(hash, glyph.BearingY);
			hash = Mix(hash, glyph.Advance);
			for (var y = 0; y < glyph.Height; y++)
				for (var x = 0; x < glyph.Width; x++)
					hash = Mix(hash, glyph.GetCoverage(x, y));
		}
		foreach (var left in characters)
			foreach (var right in characters)
				hash = Mix(hash, font.GetKerning(left, right));
		Assert.Equal(expected, hash);
	}

	[Fact]
	public void PackedFontRejectsInvalidOrTruncatedResources()
	{
		var valid = FontResources.InterTaskbarFont_14_400();
		Assert.Throws<ArgumentNullException>(() => PackedRasterFont.Load(null, "Inter"));
		Assert.Throws<ArgumentNullException>(() => PackedRasterFont.Load(valid, null));
		Assert.Throws<ArgumentException>(() => PackedRasterFont.Load(Array.Empty<byte>(), "Inter"));
		Assert.Throws<ArgumentException>(() => PackedRasterFont.Load(valid, "Wrong"));
		var badHeader = (byte[])valid.Clone();
		badHeader[0] = 0;
		Assert.Throws<ArgumentException>(() => PackedRasterFont.Load(badHeader, "Inter"));
		var badCount = (byte[])valid.Clone();
		badCount[28] = 255;
		badCount[29] = 255;
		badCount[30] = 255;
		badCount[31] = 127;
		Assert.Throws<ArgumentException>(() => PackedRasterFont.Load(badCount, "Inter"));
		var truncated = new byte[valid.Length - 1];
		Array.Copy(valid, truncated, truncated.Length);
		Assert.Throws<ArgumentException>(() => PackedRasterFont.Load(truncated, "Inter"));
		var trailing = new byte[valid.Length + 1];
		Array.Copy(valid, trailing, valid.Length);
		Assert.Throws<ArgumentException>(() => PackedRasterFont.Load(trailing, "Inter"));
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
