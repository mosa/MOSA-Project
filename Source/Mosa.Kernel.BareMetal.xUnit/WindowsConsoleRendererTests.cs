// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsConsoleRendererTests
{
	private sealed class Glyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => character == ' ' ? (byte)0 : (byte)0x80;
	}

	private sealed class Display : IDisplay
	{
		public int Width => 16;
		public int Height => 32;
		public void Present(Surface surface, Rectangle[] regions, int count) { }
	}

	[Fact]
	public void RendersOnlyAfterChangesAndHandlesCursorBlink()
	{
		var buffer = new ConsoleBuffer(2, 2, 4, 0xFFFFFFFF, 0xFF000000);
		var surface = new Surface(16, 32, 16);
		var renderer = new ConsoleRenderer(2, 2, new GlyphCache(new Glyphs()));
		Assert.False(renderer.Render(buffer, surface, false).IsEmpty);
		Assert.True(renderer.Render(buffer, surface, false).IsEmpty);
		buffer.Write('a');
		var changed = renderer.Render(buffer, surface, false);
		Assert.Equal(8, changed.Width);
		Assert.Equal(16, changed.Height);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(0, 0));
		Assert.False(renderer.Render(buffer, surface, true).IsEmpty);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(8, 0));
		Assert.True(renderer.Render(buffer, surface, true).IsEmpty);
		var secondSurface = new Surface(16, 32, 16);
		Assert.False(renderer.Render(buffer, secondSurface, true).IsEmpty);
		Assert.Equal(surface.GetPixel(0, 0), secondSurface.GetPixel(0, 0));
		renderer.Invalidate();
		Assert.False(renderer.Render(buffer, secondSurface, true).IsEmpty);
	}

	[Fact]
	public void ScrollCopiesPixelsAndDrawsTheFinalVisibleRows()
	{
		var buffer = new ConsoleBuffer(2, 2, 4, 0xFFFFFFFF, 0xFF000000);
		var surface = new Surface(16, 32, 16);
		var renderer = new ConsoleRenderer(2, 2, new GlyphCache(new Glyphs()));
		buffer.Write("a\nb");
		renderer.Render(buffer, surface, false);
		buffer.Write("\n ");
		var changed = renderer.Render(buffer, surface, false);
		Assert.Equal(32, changed.Height);
		Assert.Equal(256ul, renderer.PixelsCopied);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(0, 0));
		Assert.Equal(0xFF000000u, surface.GetPixel(0, 16));
	}

	[Fact]
	public void OccludedConsoleDefersRenderingAndCatchesUpWhenExposed()
	{
		var compositor = new Compositor(new Display());
		var window = new Window("console", 0, 0, 16, 32);
		var cover = new Window("cover", 0, 0, 16, 32);
		cover.Client.Fill(0, 0, 16, 32, 0xFF000000);
		compositor.Add(window);
		var session = new ConsoleSession(2, 2, 4, 0xFFFFFFFF, 0xFF000000);
		var snapshot = new ConsoleSnapshot(2, 2);
		var renderer = new ConsoleRenderer(2, 2, new GlyphCache(new Glyphs()));
		Assert.True(session.Write('a'));
		session.Capture(snapshot);
		renderer.Render(snapshot, window.Client, false);
		compositor.Add(cover);
		var glyphs = renderer.GlyphsRasterized;
		Assert.True(session.Write('b'));
		Assert.True(compositor.IsFullyOccluded(window));
		Assert.Equal(glyphs, renderer.GlyphsRasterized);
		compositor.SetVisible(cover, false);
		Assert.False(compositor.IsFullyOccluded(window));
		session.Capture(snapshot);
		renderer.Render(snapshot, window.Client, false);
		Assert.True(renderer.GlyphsRasterized > glyphs);
		Assert.Equal(0xFFFFFFFFu, window.Client.GetPixel(8, 0));
	}
}
