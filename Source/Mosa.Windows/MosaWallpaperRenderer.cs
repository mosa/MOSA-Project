// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows.Graphics;
using GraphicsPath = Mosa.Windows.Graphics.Path;

namespace Mosa.Windows;

/// <summary>Renders a procedural MOSA desktop background into an owned software surface.</summary>
public static class MosaWallpaperRenderer
{
	private static readonly int[] FontSizes = { 18, 32, 56, 96, 160 };
	private static readonly int[] SubtitleSizes = { 6, 8, 12, 18, 32, 56, 96 };
	private const string SubtitleBefore = "WELCOME TO ";
	private const string SubtitleEmphasis = "NOVA";
	private const string SubtitleAfter = " OPERATING SYSTEM";
	private static readonly float[] GlowWidths = { 0.055f, 0.040f, 0.028f, 0.018f, 0.010f, 0.004f, 0.001f };
	private static readonly byte[] GlowOpacities = { 8, 10, 14, 20, 32, 65, 200 };
	private static readonly float[] CyanWave = { 0f, 0.498f, 0.166f, 0.498f, 0.333f, 0.75f, 0.5f, 0.826f, 0.63f, 0.86f, 0.77f, 0.43f, 1f, 0.373f };
	private static readonly float[] BlueWave = { 0f, 0.74f, 0.17f, 0.60f, 0.30f, 0.68f, 0.5f, 0.826f, 0.63f, 0.925f, 0.80f, 0.925f, 1f, 0.825f };
	private static readonly float[] PurpleWave = { 0f, 0.99f, 0.15f, 0.96f, 0.33f, 0.86f, 0.5f, 0.85f, 0.70f, 0.83f, 0.80f, 0.62f, 1f, 0.64f };
	private static readonly float[] VioletWave = { 0f, 0.94f, 0.17f, 0.82f, 0.33f, 0.81f, 0.5f, 0.759f, 0.63f, 0.76f, 0.77f, 0.43f, 1f, 0.373f };

	/// <summary>Number of rendering stages reported by the optional progress callback.</summary>
	public const int ProgressSteps = 38;

	/// <summary>Renders using the bundled, resolution-selected Inter glyph resources.</summary>
	public static void Render(Surface surface) => Render(surface, null);

	/// <summary>Renders with bundled fonts, reporting completed rendering stages.</summary>
	public static void Render(Surface surface, Action<int> progress) => Render(surface, progress, null);

	/// <summary>Renders with an optional synchronous parallel-for implementation.</summary>
	/// <remarks>The parallel-for callback must complete every index before returning and propagate failures.</remarks>
	public static void Render(Surface surface, Action<int> progress, Action<int, int, Action<int>> parallelFor) =>
		Render(surface, progress, parallelFor, 8);

	/// <summary>Renders using the requested maximum number of parallel image bands.</summary>
	public static void Render(Surface surface, Action<int> progress, Action<int, int, Action<int>> parallelFor, int bandCount)
	{
		if (surface == null) throw new ArgumentNullException(nameof(surface));
		if (bandCount < 1 || bandCount > 32) throw new ArgumentOutOfRangeException(nameof(bandCount));
		progress?.Invoke(0);
		var layoutHeight = Math.Min((double)surface.Height, surface.Width * 9.0 / 16.0);
		var scale = Math.Min(surface.Width / 16f, surface.Height / 9f);
		var titleSize = SelectFontSize(layoutHeight * 0.095);
		var largerSize = titleSize;
		for (var index = 0; index < FontSizes.Length - 1; index++)
			if (FontSizes[index] == titleSize)
				largerSize = FontSizes[index + 1];
		var bold = InterWallpaperFont.Create(largerSize, 700);
		var regular = InterWallpaperFont.Create(largerSize, 400);
		var logoAndGap = scale * 1.4f + Math.Max(1, (int)(scale * 0.20f));
		if (logoAndGap + bold.Measure("MOSA") + regular.Measure(" Project") > surface.Width * 0.85f
			|| bold.GetGlyph('M').BearingY > layoutHeight * 0.18)
		{
			bold = InterWallpaperFont.Create(titleSize, 700);
			regular = InterWallpaperFont.Create(titleSize, 400);
		}
		progress?.Invoke(1);
		progress?.Invoke(2);
		var available = bold.Measure("MOSA") + regular.Measure(" Project");
		var spacing = Math.Max(1, (int)(scale * 0.025f));
		var lineGap = Math.Max(2, (int)(scale * 0.15f));
		RasterFont subtitle = null;
		RasterFont subtitleBold = null;
		for (var index = SubtitleSizes.Length - 1; index >= 0; index--)
		{
			var size = SubtitleSizes[index];
			if (index > 0 && size > layoutHeight * 0.027 * 1.25)
				continue;
			subtitle = InterSubtitleFont.Create(size, 400);
			subtitleBold = InterSubtitleFont.Create(size, 700);
			if (index == 0 || MeasureSubtitle(subtitle, subtitleBold, spacing) + 2 * lineGap <= available)
				break;
		}
		progress?.Invoke(3);
		RenderCore(surface, bold, regular, subtitle, subtitleBold, progress, parallelFor, bandCount);
	}

	private static int SelectFontSize(double desired)
	{
		var selected = FontSizes[0];
		var distance = Math.Abs(desired - selected);
		for (var i = 1; i < FontSizes.Length; i++)
		{
			var nextDistance = Math.Abs(desired - FontSizes[i]);
			if (nextDistance < distance)
			{
				selected = FontSizes[i];
				distance = nextDistance;
			}
		}
		return selected;
	}

	/// <summary>Renders the wallpaper and branding using caller-provided raster fonts.</summary>
	/// <remarks>The fonts should be selected for the target resolution; no bitmap scaling is performed.
	/// The caller owns the surface and is responsible for caching and presenting it.</remarks>
	public static void Render(Surface surface, RasterFont titleBold, RasterFont titleRegular, RasterFont subtitle) =>
		Render(surface, titleBold, titleRegular, subtitle, null);

	/// <summary>Renders with caller-provided fonts and reports completed rendering stages.</summary>
	public static void Render(Surface surface, RasterFont titleBold, RasterFont titleRegular, RasterFont subtitle, Action<int> progress) =>
		Render(surface, titleBold, titleRegular, subtitle, progress, null);

	/// <summary>Renders with caller-provided fonts and an optional synchronous parallel-for implementation.</summary>
	/// <remarks>The parallel-for callback must complete every index before returning and propagate failures.</remarks>
	public static void Render(Surface surface, RasterFont titleBold, RasterFont titleRegular, RasterFont subtitle,
		Action<int> progress, Action<int, int, Action<int>> parallelFor)
	{
		if (surface == null) throw new ArgumentNullException(nameof(surface));
		if (titleBold == null) throw new ArgumentNullException(nameof(titleBold));
		if (titleRegular == null) throw new ArgumentNullException(nameof(titleRegular));
		if (subtitle == null) throw new ArgumentNullException(nameof(subtitle));
		progress?.Invoke(0);
		progress?.Invoke(1);
		progress?.Invoke(2);
		progress?.Invoke(3);
		RenderCore(surface, titleBold, titleRegular, subtitle, subtitle, progress, parallelFor, 8);
	}

	private static void RenderCore(Surface surface, RasterFont titleBold, RasterFont titleRegular, RasterFont subtitle,
		RasterFont subtitleBold, Action<int> progress, Action<int, int, Action<int>> parallelFor, int bandCount)
	{
		var width = surface.Width;
		var height = surface.Height;
		var scale = Math.Min(width / 16f, height / 9f);
		surface.Fill(0, 0, width, height, 0xFF01052C);
		progress?.Invoke(4);
		var background = Gradient(0xFF01052C, 0xFF010C3B, 0xFF100246);
		background.Fill(surface, 0, 0, width, height, 0, 0, Math.Max(1, width - 1), 0, dither: true);
		progress?.Invoke(5);
		Lighting.Radial(surface, (int)(width * 0.60f), (int)(height * 0.27f), Math.Max(1, (int)(width * 0.25f)), Math.Max(1, (int)(height * 0.30f)), 0xFF001F50, additive: true);
		progress?.Invoke(6);
		Lighting.Radial(surface, 0, (int)(height * 0.49f), Math.Max(1, (int)(width * 0.32f)), Math.Max(1, (int)(height * 0.32f)), 0xFF004C78, additive: true);
		progress?.Invoke(7);
		Lighting.Radial(surface, (int)(width * 0.96f), (int)(height * 0.40f), Math.Max(1, (int)(width * 0.20f)), Math.Max(1, (int)(height * 0.18f)), 0xFF300064, additive: true);
		progress?.Invoke(8);
		Lighting.Radial(surface, (int)(width * 0.36f), (int)(height * 0.96f), Math.Max(1, (int)(width * 0.40f)), Math.Max(1, (int)(height * 0.36f)), 0xFF001D50, additive: true);
		var canvas = new Canvas(surface, 512);
		var path = new GraphicsPath(512);
		Surface previewBackup = null;
		void ReportWaveProgress(int step)
		{
			if (progress == null)
				return;
			if (step != 9 && step != 16 && step != 23 && step != 30)
			{
				progress(step);
				return;
			}
			previewBackup ??= new Surface(width, height, width);
			previewBackup.Blit(surface, 0, 0, 0, 0, width, height);
			DrawBranding(surface, canvas, path, titleBold, titleRegular, subtitle, subtitleBold, scale);
			progress(step);
			surface.Blit(previewBackup, 0, 0, 0, 0, width, height);
		}
		ReportWaveProgress(9);
		var tolerance = 0.3f;
		Canvas[] bands = null;
		if (parallelFor != null)
		{
			bands = new Canvas[Math.Min(bandCount, height)];
			for (var index = 0; index < bands.Length; index++)
			{
				var top = height * index / bands.Length;
				var bottom = height * (index + 1) / bands.Length;
				bands[index] = new Canvas(surface, 512);
				bands[index].ClipRect(0, top, width, bottom - top);
			}
		}

		DrawGlowWave(canvas, bands, parallelFor, width, height, PurpleWave, 0xFF0876DF, 0xFFD52BFF, tolerance, ReportWaveProgress, 9);
		DrawGlowWave(canvas, bands, parallelFor, width, height, VioletWave, 0xFF0870DF, 0xFFAA38F8, tolerance, ReportWaveProgress, 16);
		DrawGlowWave(canvas, bands, parallelFor, width, height, BlueWave, 0xFF168BDD, 0xFFDE65FF, tolerance, ReportWaveProgress, 23);
		DrawGlowWave(canvas, bands, parallelFor, width, height, CyanWave, 0xFF60E8FF, 0xFFD57BFF, tolerance, ReportWaveProgress, 30);
		Lighting.Radial(surface, (int)(width * 0.5f), (int)(height * 0.826f), Math.Max(1, (int)(width * 0.035f)), Math.Max(1, (int)(height * 0.025f)), 0xB090B0B0, additive: true);
		if (height > 1)
		{
			var fadeStart = Math.Min(height - 2, (int)(height * 0.89f));
			Gradient(0, 0x2000020B, 0x40000316).Fill(surface, 0, fadeStart, width, height - fadeStart,
				0, fadeStart, 0, height - 1, dither: true);
		}

		DrawBranding(surface, canvas, path, titleBold, titleRegular, subtitle, subtitleBold, scale);
		progress?.Invoke(ProgressSteps);
	}

	private static void DrawGlowWave(Canvas canvas, Canvas[] bands, Action<int, int, Action<int>> parallelFor,
		int width, int height, float[] points, uint start, uint end,
		float tolerance, Action<int> progress, int completed)
	{
		var paths = new[] { new GraphicsPath(512), new GraphicsPath(512), new GraphicsPath(512), new GraphicsPath(512) };
		var gradients = new LinearGradient[paths.Length];
		for (var layer = 0; layer < GlowWidths.Length; layer++)
		{
			var subdivisions = layer == GlowWidths.Length - 1 ? 1 : paths.Length;
			for (var part = 0; part < subdivisions; part++)
			{
				var glowWidth = layer == GlowWidths.Length - 1 ? GlowWidths[layer]
					: GlowWidths[layer] + (GlowWidths[layer + 1] - GlowWidths[layer]) * part / subdivisions;
				var halfWidth = Math.Max(0.25f, height * glowWidth);
				var path = paths[part];
				path.Clear();
				path.MoveTo(points[0] * width, points[1] * height - halfWidth);
				path.CubicTo(points[2] * width, points[3] * height - halfWidth, points[4] * width, points[5] * height - halfWidth, points[6] * width, points[7] * height - halfWidth, tolerance);
				path.CubicTo(points[8] * width, points[9] * height - halfWidth, points[10] * width, points[11] * height - halfWidth, points[12] * width, points[13] * height - halfWidth, tolerance);
				path.LineTo(points[12] * width, points[13] * height + halfWidth);
				path.CubicTo(points[10] * width, points[11] * height + halfWidth, points[8] * width, points[9] * height + halfWidth, points[6] * width, points[7] * height + halfWidth, tolerance);
				path.CubicTo(points[4] * width, points[5] * height + halfWidth, points[2] * width, points[3] * height + halfWidth, points[0] * width, points[1] * height + halfWidth, tolerance);
				path.Close();
				var opacity = (byte)(GlowOpacities[layer] / subdivisions + (part < GlowOpacities[layer] % subdivisions ? 1 : 0));
				var first = Color32.Opacity(start, opacity);
				var last = Color32.Opacity(end, opacity);
				gradients[part] = Gradient(first, Color32.Interpolate(first, last, 32768), last);
			}
			void RenderBand(Canvas target)
			{
				for (var part = 0; part < subdivisions; part++)
					target.FillPath(paths[part], gradients[part], 0, 0, width, 0, dither: true);
			}
			if (parallelFor == null)
				RenderBand(canvas);
			else
				parallelFor(0, bands.Length, index => RenderBand(bands[index]));
			progress?.Invoke(completed + layer + 1);
		}
	}

	private static void DrawBranding(Surface surface, Canvas canvas, GraphicsPath path, RasterFont bold, RasterFont regular, RasterFont subtitle, RasterFont subtitleBold, float scale)
	{
		var w = surface.Width;
		var h = surface.Height;
		var clip = new Rectangle(0, 0, w, h);
		var gap = Math.Max(1, (int)(scale * 0.20f));
		var logoSize = scale * 1.4f;
		var boldWidth = bold.Measure("MOSA");
		var regularWidth = regular.Measure(" Project");
		var total = logoSize + gap + boldWidth + regularWidth;
		var left = (w - total) * 0.5f;
		var titleCenterY = h * 0.187f;
		var titleBearing = bold.GetGlyph('M').BearingY;
		var baseline = (int)(titleCenterY + titleBearing * 0.5f);
		var upwardShift = Math.Max(0, (baseline - titleBearing) / 2);
		titleCenterY -= upwardShift;
		baseline -= upwardShift;
		var logoLeft = Math.Max(0, (int)(left - 2));
		var logoTop = Math.Max(0, (int)(titleCenterY - logoSize * 0.4f - 2));
		var logoRight = Math.Min(w, (int)(left + logoSize + 3));
		var logoBottom = Math.Min(h, (int)(titleCenterY + logoSize * 0.8f + 3));
		if (logoRight > logoLeft && logoBottom > logoTop)
		{
			var background = new Surface(logoRight - logoLeft, logoBottom - logoTop, logoRight - logoLeft);
			background.Blit(surface, logoLeft, logoTop, 0, 0, background.Width, background.Height);
			var mask = new Surface(background.Width, background.Height, background.Width);
			var maskCanvas = new Canvas(mask, 16);
			var maskPath = new GraphicsPath(16);
			for (var layer = 2; layer >= 0; layer--)
			{
				var cy = titleCenterY + (layer * 0.19f - 0.08f) * logoSize;
				if (layer != 2)
				{
					var border = Math.Max(0.5f, logoSize * 0.06f);
					mask.Fill(0, 0, mask.Width, mask.Height, 0);
					maskPath.Clear();
					Diamond(maskPath, left - logoLeft - border, cy - logoTop, logoSize + 2 * border, logoSize * 0.44f + 2 * border);
					maskCanvas.FillPath(maskPath, new Paint(0xFFFFFFFF));
					for (var y = 0; y < mask.Height; y++)
						for (var x = 0; x < mask.Width; x++)
						{
							var coverage = (int)(mask.GetPixel(x, y) >> 24);
							if (coverage != 0)
								surface.BlendPixelCoverage(logoLeft + x, logoTop + y, background.GetPixel(x, y), coverage);
						}
				}
				path.Clear();
				Diamond(path, left, cy, logoSize, logoSize * 0.44f);
				var gradient = layer == 0 ? Gradient(0xFFFFFFFF, 0xFFF4FAFF, 0xFFCCDFFB)
					: layer == 1 ? Gradient(0xFF34D9FF, 0xFF168FFF, 0xFF345CF4)
					: Gradient(0xFF7C55E8, 0xFF7135D5, 0xFFA327CF);
				canvas.FillPath(path, gradient, (int)left, (int)cy, (int)(left + Math.Max(1f, logoSize)), (int)cy);
			}
		}
		var textX = (int)(left + logoSize + gap);
		bold.Draw(surface, "MOSA", textX, baseline, 0xFFFFFFFF, clip);
		regular.Draw(surface, " Project", textX + boldWidth, baseline, 0xFFF0F7FF, clip);
		var spacing = Math.Max(1, (int)(scale * 0.025f));
		var subtitleWidth = MeasureSubtitle(subtitle, subtitleBold, spacing);
		var lineGap = Math.Max(2, (int)(scale * 0.15f));
		var lineY = Math.Max((int)(h * 0.265f) - upwardShift,
			baseline + Math.Max(bold.Descent, regular.Descent) + subtitle.GetGlyph('O').BearingY / 2 + lineGap);
		var subBaseline = lineY + subtitle.GetGlyph('O').BearingY / 2;
		var titleRight = textX + boldWidth + regularWidth;
		var lineLeft = textX;
		var subtitleLeft = lineLeft + (titleRight - lineLeft - subtitleWidth) / 2;
		var subtitleClip = clip.Intersect(new Rectangle(lineLeft, 0, Math.Max(0, titleRight - lineLeft), h));
		subtitle.Draw(surface, SubtitleBefore, subtitleLeft, subBaseline, 0xFFDCEAFF, subtitleClip, TextAlignment.Left, spacing);
		var emphasisLeft = subtitleLeft + subtitle.Measure(SubtitleBefore, spacing) + spacing;
		subtitleBold.Draw(surface, SubtitleEmphasis, emphasisLeft, subBaseline, 0xFFFFFFFF, subtitleClip, TextAlignment.Left, spacing);
		var afterLeft = emphasisLeft + subtitleBold.Measure(SubtitleEmphasis, spacing) + spacing;
		subtitle.Draw(surface, SubtitleAfter, afterLeft, subBaseline, 0xFFDCEAFF, subtitleClip, TextAlignment.Left, spacing);
		var subtitleRight = subtitleLeft + subtitleWidth;
		surface.BlendFill(lineLeft, lineY, Math.Max(0, subtitleLeft - lineGap - lineLeft), 1, 0x80607080);
		var rightStart = subtitleRight + lineGap;
		surface.BlendFill(rightStart, lineY, Math.Max(0, titleRight - rightStart), 1, 0x80607080);
	}

	internal static int MeasureSubtitle(RasterFont regular, RasterFont bold, int spacing) =>
		regular.Measure(SubtitleBefore, spacing) + bold.Measure(SubtitleEmphasis, spacing)
		+ regular.Measure(SubtitleAfter, spacing) + 2 * spacing;

	private static void Diamond(GraphicsPath path, float left, float centerY, float width, float height)
	{
		path.MoveTo(left, centerY);
		path.LineTo(left + width * 0.5f, centerY - height * 0.5f);
		path.LineTo(left + width, centerY);
		path.LineTo(left + width * 0.5f, centerY + height * 0.5f);
		path.Close();
	}

	private static LinearGradient Gradient(uint start, uint middle, uint end) => new LinearGradient(new[]
	{
		new GradientStop(0, start),
		new GradientStop(32768, middle),
		new GradientStop(65536, end)
	});
}
