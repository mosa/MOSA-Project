// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Mosa.Windows.Graphics;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsWallpaperTests
{
	private sealed class TestDisplay : IDisplay
	{
		public int Width => 320;
		public int Height => 180;
		public Surface Frame { get; } = new Surface(320, 180, 323);
		public int PresentCount { get; private set; }

		public void Present(Surface surface, Rectangle[] regions, int count)
		{
			for (var i = 0; i < count; i++)
			{
				var region = regions[i];
				Frame.Blit(surface, region.X, region.Y, region.X, region.Y, region.Width, region.Height);
			}
			PresentCount++;
		}
	}

	private static RasterFont Font() => new RasterFont("Test", 8, 400, 6, 2, 0,
		new[] { new RasterGlyph('?', 1, 1, 0, 1, 2, new byte[] { 255 }) },
		new KerningPair[0], '?');

	[Fact]
	public void MovingWindowsAndCursorRestoresCachedWallpaper()
	{
		var display = new TestDisplay();
		var compositor = new Compositor(display);
		var font = Font();
		MosaWallpaperRenderer.Render(compositor.Background, font, font, font);
		var wallpaper = compositor.Background;
		var original = wallpaper.GetPixel(20, 120);
		var window = new Window("window", 20, 120, 12, 12);
		window.Client.Fill(0, 0, 12, 12, 0xFFFF0000);
		var cursor = new Window("cursor", 70, 120, 3, 3, WindowLayer.Cursor);
		cursor.Client.Fill(0, 0, 3, 3, 0xFFFFFFFF);
		compositor.Add(window);
		compositor.Add(cursor);
		compositor.Render();
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(20, 120));
		Assert.Equal(0xFFFFFFFFu, display.Frame.GetPixel(70, 120));

		compositor.Move(window, 40, 120);
		compositor.Move(cursor, 90, 120);
		compositor.Render();
		Assert.Same(wallpaper, compositor.Background);
		Assert.Equal(original, display.Frame.GetPixel(20, 120));
		Assert.Equal(wallpaper.GetPixel(70, 120), display.Frame.GetPixel(70, 120));
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(40, 120));
		Assert.Equal(0xFFFFFFFFu, display.Frame.GetPixel(90, 120));
		var count = display.PresentCount;
		compositor.Render();
		Assert.Equal(count, display.PresentCount);
	}

	[Theory]
	[InlineData(320, 240)]
	[InlineData(160, 90)]
	[InlineData(240, 90)]
	public void RenderIsDeterministicAndOpaqueWithPaddedStride(int width, int height)
	{
		var first = new Surface(width, height, width + 3);
		var second = new Surface(width, height, width);
		var font = Font();
		var progress = new List<int>();
		MosaWallpaperRenderer.Render(first, font, font, font);
		MosaWallpaperRenderer.Render(second, font, font, font, progress.Add,
			(start, end, action) => System.Threading.Tasks.Parallel.For(start, end, action));
		Assert.Equal(MosaWallpaperRenderer.ProgressSteps + 1, progress.Count);
		for (var step = 0; step < progress.Count; step++)
			Assert.Equal(step, progress[step]);
		Assert.True(first.IsOpaque);
		for (var y = 0; y < height; y++)
			for (var x = 0; x < width; x++)
			{
				var pixel = first.GetPixel(x, y);
				Assert.Equal(255u, pixel >> 24);
				Assert.Equal(pixel, second.GetPixel(x, y));
			}
		Assert.NotEqual(first.GetPixel(0, 0), first.GetPixel(width / 2, height * 3 / 4));
	}

	[Fact]
	public void ProgressiveFramesShowBrandingBeforeWavesAndPreserveFinalPixels()
	{
		var surface = new Surface(640, 360, 643);
		var baseline = new Surface(640, 360, 640);
		var font = Font();
		MosaWallpaperRenderer.Render(baseline, font, font, font);
		var snapshots = new Dictionary<int, uint>();
		const int logoX = 284;
		const int logoY = 37;
		MosaWallpaperRenderer.Render(surface, font, font, font, step =>
		{
			if (step == 8 || step == 9 || step == 16 || step == 23 || step == 30 || step == 38)
				snapshots.Add(step, surface.GetPixel(logoX, logoY));
		});
		Assert.NotEqual(snapshots[8], snapshots[9]);
		Assert.Equal(snapshots[9], snapshots[16]);
		Assert.Equal(snapshots[9], snapshots[23]);
		Assert.Equal(snapshots[9], snapshots[30]);
		Assert.Equal(snapshots[9], snapshots[38]);
		for (var y = 0; y < surface.Height; y++)
			for (var x = 0; x < surface.Width; x++)
				Assert.Equal(baseline.GetPixel(x, y), surface.GetPixel(x, y));
	}

	[Fact]
	public void WaveLayersUseOneParallelDispatchAndRequestedBands()
	{
		var surface = new Surface(320, 180, 320);
		var baseline = new Surface(320, 180, 320);
		MosaWallpaperRenderer.Render(baseline);
		var calls = 0;
		MosaWallpaperRenderer.Render(surface, null, (start, end, action) =>
		{
			Assert.Equal(0, start);
			Assert.Equal(16, end);
			calls++;
			System.Threading.Tasks.Parallel.For(start, end, action);
		}, 16);
		Assert.Equal(28, calls);
		for (var y = 0; y < surface.Height; y++)
			for (var x = 0; x < surface.Width; x++)
				Assert.Equal(baseline.GetPixel(x, y), surface.GetPixel(x, y));
		Assert.Throws<ArgumentOutOfRangeException>(() => MosaWallpaperRenderer.Render(surface, null, null, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => MosaWallpaperRenderer.Render(surface, null, null, 33));
	}

	[Theory]
	[InlineData(0.02f, 0.02f, 2, 4, 44)]
	[InlineData(0.30f, 0.10f, 1, 10, 53)]
	[InlineData(0.60f, 0.25f, 1, 40, 136)]
	[InlineData(0.45f, 0.43f, 1, 15, 58)]
	[InlineData(0.98f, 0.55f, 14, 1, 67)]
	public void BackgroundMatchesReferenceNegativeSpace(float x, float y, int red, int green, int blue)
	{
		var surface = new Surface(640, 360, 643);
		var font = Font();
		MosaWallpaperRenderer.Render(surface, font, font, font);
		var pixel = surface.GetPixel((int)(x * 639), (int)(y * 359));
		Assert.InRange(System.Math.Abs((int)((pixel >> 16) & 255) - red), 0, 15);
		Assert.InRange(System.Math.Abs((int)((pixel >> 8) & 255) - green), 0, 15);
		Assert.InRange(System.Math.Abs((int)(pixel & 255) - blue), 0, 15);
	}

	[Theory]
	[InlineData(0f, 0.498f)]
	[InlineData(0f, 0.74f, 140)]
	[InlineData(0f, 0.99f, 130)]
	[InlineData(0f, 0.94f, 130)]
	[InlineData(0.1f, 0.524f)]
	[InlineData(0.2f, 0.589f)]
	[InlineData(0.3f, 0.678f)]
	[InlineData(0.4f, 0.764f)]
	[InlineData(0.5f, 0.826f)]
	[InlineData(0.6f, 0.780f)]
	[InlineData(0.7f, 0.667f)]
	[InlineData(0.8f, 0.535f)]
	[InlineData(0.9f, 0.432f)]
	[InlineData(0.998f, 0.373f)]
	[InlineData(0.998f, 0.640f)]
	[InlineData(0.998f, 0.825f)]
	public void ContinuousWavesReachReferenceLandmarksAndBothScreenEdges(float x, float y, int minimumChannel = 175)
	{
		var surface = new Surface(640, 360, 643);
		var font = Font();
		MosaWallpaperRenderer.Render(surface, font, font, font);
		var peak = 0u;
		for (var row = System.Math.Max(0, (int)((y - 0.035f) * 360)); row < System.Math.Min(360, (int)((y + 0.035f) * 360)); row++)
		{
			var pixel = surface.GetPixel((int)(x * 639), row);
			peak = System.Math.Max(peak, System.Math.Max((pixel >> 16) & 255, System.Math.Max((pixel >> 8) & 255, pixel & 255)));
		}
		Assert.True(peak > minimumChannel);
	}

	[Theory]
	[InlineData(320, 180)]
	[InlineData(640, 360)]
	public void GlowingWaveHasBrightCoreAndFadesIntoBackground(int width, int height)
	{
		var surface = new Surface(width, height, width + 3);
		var font = Font();
		MosaWallpaperRenderer.Render(surface, font, font, font);
		var x = (int)(width * 0.15f);
		uint peakGreen = 0;
		for (var y = (int)(height * 0.54f); y < (int)(height * 0.59f); y++)
			peakGreen = System.Math.Max(peakGreen, (surface.GetPixel(x, y) >> 8) & 255);
		var outside = (surface.GetPixel(x, (int)(height * 0.64f)) >> 8) & 255;
		var crossing = surface.GetPixel((int)(width * 0.49f), (int)(height * 0.83f));
		var bottom = surface.GetPixel((int)(width * 0.95f), height - 1);
		Assert.True(peakGreen > outside + 70);
		Assert.True(((crossing >> 8) & 255) > 160);
		Assert.True((bottom & 255) < 110);
	}

	[Fact]
	public void WaveOuterGlowTransitionsGraduallyBetweenAdjacentRows()
	{
		const int width = 1280;
		const int height = 720;
		var surface = new Surface(width, height, width);
		var font = Font();
		MosaWallpaperRenderer.Render(surface, font, font, font);
		var x = width / 10;
		var largestStep = 0;
		for (var y = 330; y < 369; y++)
		{
			var current = (int)((surface.GetPixel(x, y) >> 8) & 255);
			var next = (int)((surface.GetPixel(x, y + 1) >> 8) & 255);
			largestStep = System.Math.Max(largestStep, System.Math.Abs(next - current));
		}
		Assert.True(largestStep <= 10, $"Largest adjacent green-channel step was {largestStep}.");
	}

	[Fact]
	public void LogoHasFilledFacesSeparatedByBackgroundGaps()
	{
		const int width = 1280;
		const int height = 720;
		var surface = new Surface(width, height, width);
		var font = Font();
		MosaWallpaperRenderer.Render(surface, font, font, font);
		var scale = height / 9f;
		var size = scale * 1.4f;
		var left = (width - (size + (int)(scale * 0.20f) + font.Measure("MOSA") + font.Measure(" Project"))) * 0.5f;
		var centerX = (int)(left + size * 0.5f);
		var oldBaseline = (int)(height * 0.187f + font.GetGlyph('M').BearingY * 0.5f);
		var titleY = height * 0.187f - (oldBaseline - font.GetGlyph('M').BearingY) / 2;
		var top = surface.GetPixel(centerX, (int)(titleY - size * 0.08f));
		var middle = surface.GetPixel(centerX, (int)(titleY + size * 0.26f));
		var gap = surface.GetPixel(centerX, (int)(titleY + size * 0.36f));
		var bottom = surface.GetPixel(centerX, (int)(titleY + size * 0.45f));
		Assert.True(((top >> 16) & 255) > 200 && ((top >> 8) & 255) > 200);
		Assert.True(((middle >> 8) & 255) > 100 && (middle & 255) > 150);
		Assert.True(((bottom >> 16) & 255) > 70 && (bottom & 255) > 100);
		Assert.True(((gap >> 16) & 255) < 60 && ((gap >> 8) & 255) < 60);
		foreach (var gapStart in new[] { 0.14f, 0.33f })
		{
			var darkPixels = 0;
			for (var y = (int)(titleY + size * gapStart); y < (int)(titleY + size * (gapStart + 0.10f)); y++)
			{
				var pixel = surface.GetPixel(centerX, y);
				if (((pixel >> 16) & 255) < 60 && ((pixel >> 8) & 255) < 60)
					darkPixels++;
			}
			Assert.InRange(darkPixels / size, 0.04f, 0.075f);
		}
	}

	[Fact]
	public void SubtitleAndDecorativeLinesStayUnderTitleNotDiamonds()
	{
		const int width = 640;
		const int height = 360;
		var title = new RasterFont("Title", 8, 400, 6, 2, 0,
			new[] { new RasterGlyph('?', 1, 1, 2, 1, 12, new byte[] { 255 }) }, new KerningPair[0], '?');
		var subtitle = new RasterFont("Subtitle", 8, 400, 6, 2, 0,
			new[] { new RasterGlyph('?', 1, 1, 4, 1, 2, new byte[] { 255 }) }, new KerningPair[0], '?');
		var surface = new Surface(width, height, width);
		MosaWallpaperRenderer.Render(surface, title, title, subtitle);
		var scale = height / 9f;
		var logoSize = scale * 1.4f;
		var gap = (int)(scale * 0.20f);
		var left = (width - (logoSize + gap + title.Measure("MOSA") + title.Measure(" Project"))) * 0.5f;
		var visibleLeft = (int)(left + logoSize + gap) + 2;
		const int titleY = 33;
		const int lineY = 62;
		Assert.Equal(((int)(height * 0.187f + 0.5f) - 1 + 1) / 2, titleY);
		var subtitleY = lineY - 1;
		var textX = (int)(left + logoSize + gap);
		var titleRight = textX + title.Measure("MOSA") + title.Measure(" Project");
		var subtitleLeft = textX + (titleRight - textX - MosaWallpaperRenderer.MeasureSubtitle(subtitle, subtitle, 1)) / 2;
		var novaLeft = subtitleLeft + subtitle.Measure("WELCOME TO ", 1) + 1;
		var afterLeft = novaLeft + subtitle.Measure("NOVA", 1) + 1;
		Assert.True(subtitleLeft > textX);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(visibleLeft, titleY));
		Assert.Equal(0xFFDCEAFFu, surface.GetPixel(subtitleLeft + 4, subtitleY));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(novaLeft + 4, subtitleY));
		Assert.Equal(0xFFDCEAFFu, surface.GetPixel(afterLeft + 4, subtitleY));
		Assert.NotEqual(surface.GetPixel(textX - 1, lineY), surface.GetPixel(textX, lineY));
		var lineGreen = (surface.GetPixel(titleRight - 1, lineY) >> 8) & 255;
		var backgroundGreen = (surface.GetPixel(titleRight - 1, lineY + 2) >> 8) & 255;
		Assert.True(lineGreen > backgroundGreen + 20);
		var outsideGreen = (int)((surface.GetPixel(titleRight + 1, lineY) >> 8) & 255);
		var outsideBackgroundGreen = (int)((surface.GetPixel(titleRight + 1, lineY + 2) >> 8) & 255);
		Assert.InRange(System.Math.Abs(outsideGreen - outsideBackgroundGreen), 0, 2);
	}

	[Fact]
	public void OversizedSubtitleIsClippedBeforeTheDiamond()
	{
		const int width = 640;
		const int height = 360;
		var title = Font();
		var subtitle = new RasterFont("Wide", 8, 400, 6, 2, 0,
			new[] { new RasterGlyph('?', 1, 1, 0, 1, 10, new byte[] { 255 }) }, new KerningPair[0], '?');
		var surface = new Surface(width, height, width);
		MosaWallpaperRenderer.Render(surface, title, title, subtitle);
		var scale = height / 9f;
		var logoSize = scale * 1.4f;
		var gap = (int)(scale * 0.20f);
		var left = (width - (logoSize + gap + title.Measure("MOSA") + title.Measure(" Project"))) * 0.5f;
		var textX = (int)(left + logoSize + gap);
		var titleRight = textX + title.Measure("MOSA") + title.Measure(" Project");
		var lineY = (int)(height * 0.265f) - ((int)(height * 0.187f + 0.5f) - 1) / 2;
		var visiblePixels = 0;
		for (var x = 0; x < width; x++)
		{
			var pixel = surface.GetPixel(x, lineY - 1);
			if (pixel != 0xFFDCEAFFu && pixel != 0xFFFFFFFFu) continue;
			Assert.InRange(x, textX, titleRight - 1);
			visiblePixels++;
		}
		Assert.True(visiblePixels > 0);
	}

	[Fact]
	public void BundledTitleUsesLargerFontAtDesktopResolution()
	{
		const int width = 640;
		const int height = 360;
		var surface = new Surface(width, height, width);
		var expected = new Surface(width, height, width);
		var bold = InterWallpaperFont.Create(56, 700);
		var regular = InterWallpaperFont.Create(56, 400);
		var scale = height / 9f;
		var logoSize = scale * 1.4f;
		var gap = (int)(scale * 0.20f);
		var left = (width - (logoSize + gap + bold.Measure("MOSA") + regular.Measure(" Project"))) * 0.5f;
		var textX = (int)(left + logoSize + gap);
		var bearing = bold.GetGlyph('M').BearingY;
		var baseline = (int)(height * 0.187f + bearing * 0.5f);
		baseline -= Math.Max(0, (baseline - bearing) / 2);
		var clip = new Rectangle(0, 0, width, height);
		bold.Draw(expected, "MOSA", textX, baseline, 0xFFFFFFFF, clip);
		regular.Draw(expected, " Project", textX + bold.Measure("MOSA"), baseline, 0xFFF0F7FF, clip);
		var checkedPixels = 0;
		MosaWallpaperRenderer.Render(surface, step =>
		{
			if (step != 9) return;
			for (var y = 0; y <= baseline; y++)
				for (var x = textX; x < width; x++)
				{
					var pixel = expected.GetPixel(x, y);
					if (pixel != 0xFFFFFFFFu && pixel != 0xFFF0F7FFu) continue;
					Assert.Equal(pixel, surface.GetPixel(x, y));
					checkedPixels++;
				}
		});
		Assert.True(checkedPixels > 100);
	}

	[Fact]
	public void RenderHandlesOnePixelSurface()
	{
		var surface = new Surface(1, 1, 1);
		var font = Font();
		MosaWallpaperRenderer.Render(surface, font, font, font);
		Assert.Equal(255u, surface.GetPixel(0, 0) >> 24);
	}

	[Fact]
	public void LightingClipsToSurfaceAndLeavesOutsideEllipseUnchanged()
	{
		var surface = new Surface(4, 4, 7);
		surface.Fill(0, 0, 4, 4, 0xFF000000);
		Lighting.Radial(surface, 0, 0, 2, 2, 0x80800000);
		Assert.Equal(0xFF800000u, surface.GetPixel(0, 0));
		Assert.Equal(0xFF480000u, surface.GetPixel(1, 0));
		Assert.Equal(0xFF000000u, surface.GetPixel(2, 0));
		Assert.Equal(0xFF000000u, surface.GetPixel(3, 3));
	}

	[Fact]
	public void BundledFontsContainWallpaperCharactersAtEverySizeAndWeight()
	{
		foreach (var size in new[] { 18, 32, 56, 96, 160 })
			foreach (var weight in new[] { 400, 700 })
			{
				var font = InterWallpaperFont.Create(size, weight);
				Assert.Equal(size, font.PixelSize);
				Assert.Equal(weight, font.Weight);
				foreach (var character in "MOSA ProjectOPERATING SYSTEM")
					Assert.Equal((int)character, font.GetGlyph(character).CodePoint);
				Assert.True(font.Measure("MOSA Project") > 0);
			}
	}

	[Fact]
	public void BundledSubtitleFontsContainEveryWelcomeCharacter()
	{
		foreach (var size in new[] { 6, 8, 12, 18, 32, 56, 96 })
			foreach (var weight in new[] { 400, 700 })
			{
				var font = InterSubtitleFont.Create(size, weight);
				Assert.Equal(size, font.PixelSize);
				Assert.Equal(weight, font.Weight);
				foreach (var character in "WELCOME TO NOVA OPERATING SYSTEM")
					Assert.Equal((int)character, font.GetGlyph(character).CodePoint);
			}
	}

	[Fact]
	public void BundledFontDesktopRenderPreservesNativeSampleAndParallelPixels()
	{
		var surface = new Surface(640, 480, 640);
		var parallel = new Surface(640, 480, 643);
		MosaWallpaperRenderer.Render(surface);
		MosaWallpaperRenderer.Render(parallel, null,
			(start, end, action) => System.Threading.Tasks.Parallel.For(start, end, action));
		Assert.Equal(4280891027u, surface.GetPixel(320, 365));
		Assert.True(surface.IsOpaque);
		Assert.True(parallel.IsOpaque);
		for (var y = 0; y < surface.Height; y++)
			for (var x = 0; x < surface.Width; x++)
				Assert.Equal(surface.GetPixel(x, y), parallel.GetPixel(x, y));
	}

	[Fact]
	public void BundledFontRendererUsesOpaqueBackground()
	{
		var surface = new Surface(320, 240, 324);
		var progress = new List<int>();
		MosaWallpaperRenderer.Render(surface, progress.Add);
		Assert.Equal(MosaWallpaperRenderer.ProgressSteps + 1, progress.Count);
		for (var step = 0; step < progress.Count; step++)
			Assert.Equal(step, progress[step]);
		Assert.True(surface.IsOpaque);
		Assert.Equal(255u, surface.GetPixel(160, 120) >> 24);
	}
}
