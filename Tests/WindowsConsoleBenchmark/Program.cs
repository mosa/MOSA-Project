// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Diagnostics;
using Mosa.Windows;

internal sealed class BenchmarkGlyphs : IGlyphSource
{
	public byte GetRow(char character, int row) => character == ' ' ? (byte)0 : (byte)0x7E;
}

internal static class Program
{
	private static ConsoleBuffer CreateBuffer() => new ConsoleBuffer(80, 24, 2000, 0xFFFFFFFF, 0xFF000000);
	private static Surface CreateSurface() => new Surface(640, 384, 640);

	private static void Main()
	{
		Console.WriteLine("Host .NET " + Environment.Version + "; synthetic 8x16 glyphs; one measurement per workload.");
		foreach (var count in new[] { 100, 1000, 10000, 100000 })
		{
			var buffer = CreateBuffer();
			var renderer = new ConsoleRenderer(80, 24, new GlyphCache(new BenchmarkGlyphs()));
			var surface = CreateSurface();
			renderer.Render(buffer, surface, false);
			var glyphs = renderer.GlyphsRasterized;
			var timer = Stopwatch.StartNew();
			for (var i = 0; i < count; i++)
				buffer.Write("A line of test output\n");
			timer.Stop();
			var processing = timer.Elapsed.TotalMilliseconds;
			timer.Restart();
			renderer.Render(buffer, surface, false);
			timer.Stop();
			Console.WriteLine($"lines={count} processing_ms={processing:F3} final_render_ms={timer.Elapsed.TotalMilliseconds:F3} frames=1 glyphs={renderer.GlyphsRasterized - glyphs} copied_pixels={renderer.PixelsCopied}");
		}

		var incrementalBuffer = CreateBuffer();
		var redrawBuffer = CreateBuffer();
		var incrementalSurface = CreateSurface();
		var redrawSurface = CreateSurface();
		var incremental = new ConsoleRenderer(80, 24, new GlyphCache(new BenchmarkGlyphs()));
		var redraw = new ConsoleRenderer(80, 24, new GlyphCache(new BenchmarkGlyphs()));
		for (var i = 0; i < 24; i++)
		{
			incrementalBuffer.Write("line\n");
			redrawBuffer.Write("line\n");
		}
		incremental.Render(incrementalBuffer, incrementalSurface, false);
		redraw.Render(redrawBuffer, redrawSurface, false);
		var incrementalGlyphs = incremental.GlyphsRasterized;
		var redrawGlyphs = redraw.GlyphsRasterized;
		var watch = Stopwatch.StartNew();
		for (var i = 0; i < 100; i++)
		{
			incrementalBuffer.Write("line\n");
			incremental.Render(incrementalBuffer, incrementalSurface, false);
		}
		watch.Stop();
		var incrementalMilliseconds = watch.Elapsed.TotalMilliseconds;
		watch.Restart();
		for (var i = 0; i < 100; i++)
		{
			redrawBuffer.Write("line\n");
			redraw.Invalidate();
			redraw.Render(redrawBuffer, redrawSurface, false);
		}
		watch.Stop();
		for (var y = 0; y < 384; y++)
			for (var x = 0; x < 640; x++)
				if (incrementalSurface.GetPixel(x, y) != redrawSurface.GetPixel(x, y))
					throw new InvalidOperationException("Scroll output mismatch.");
		Console.WriteLine($"100_scrolls incremental_ms={incrementalMilliseconds:F3} full_redraw_ms={watch.Elapsed.TotalMilliseconds:F3} incremental_glyphs={incremental.GlyphsRasterized - incrementalGlyphs} full_glyphs={redraw.GlyphsRasterized - redrawGlyphs} incremental_copied_pixels={incremental.PixelsCopied}; outputs identical");
	}
}
