// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class MousePointerTests
{
	[Fact]
	public void ArrowHasTransparentBackgroundOutlinedHeadAndStem()
	{
		var pointer = MousePointer.CreateArrow();
		Assert.Equal(18, pointer.Width);
		Assert.Equal(26, pointer.Height);
		Assert.False(pointer.IsOpaque);
		Assert.Equal(0u, pointer.GetPixel(15, 0));
		Assert.Equal(0u, pointer.GetPixel(0, 23));
		Assert.Equal(0xFF101820u, pointer.GetPixel(0, 10));
		Assert.Equal(0xFFFFFFFFu, pointer.GetPixel(3, 8));
		Assert.NotEqual(0u, pointer.GetPixel(9, 20));
		var antialiased = false;
		for (var y = 0; y < pointer.Height; y++)
			for (var x = 0; x < pointer.Width; x++)
			{
				var pixel = pointer.GetPixel(x, y);
				var alpha = pixel >> 24;
				antialiased |= alpha > 0 && alpha < 255;
				Assert.True(((pixel >> 16) & 255) <= alpha);
				Assert.True(((pixel >> 8) & 255) <= alpha);
				Assert.True((pixel & 255) <= alpha);
			}
		Assert.True(antialiased);
	}

	[Fact]
	public void ResizePointersAreDistinctCenteredAndPremultiplied()
	{
		var horizontal = MousePointer.CreateResize(true, false);
		var vertical = MousePointer.CreateResize(false, true);
		var diagonal = MousePointer.CreateResize(true, true);
		Assert.Throws<System.ArgumentException>(() => MousePointer.CreateResize(false, false));
		Assert.NotEqual(0u, horizontal.GetPixel(8, 12));
		Assert.NotEqual(0u, vertical.GetPixel(8, 12));
		Assert.NotEqual(0u, diagonal.GetPixel(8, 12));
		Assert.NotEqual(horizontal.GetPixel(1, 12), vertical.GetPixel(1, 12));
		Assert.NotEqual(vertical.GetPixel(8, 5), diagonal.GetPixel(8, 5));
		foreach (var image in new[] { horizontal, vertical, diagonal })
		{
			Assert.Equal(18, image.Width);
			Assert.Equal(26, image.Height);
			Assert.Equal(0u, image.GetPixel(0, 0));
			for (var y = 0; y < image.Height; y++)
				for (var x = 0; x < image.Width; x++)
				{
					var pixel = image.GetPixel(x, y);
					var alpha = pixel >> 24;
					Assert.True(((pixel >> 16) & 255) <= alpha && ((pixel >> 8) & 255) <= alpha && (pixel & 255) <= alpha);
				}
		}
	}

	[Fact]
	public void MovingArrowRestoresBackgroundAndClipsAtScreenEdges()
	{
		var display = new TestDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 40, 40, 0xFF345678);
		var pointer = MousePointer.CreateArrow();
		var cursor = new Window("Cursor", 0, 0, pointer.Width, pointer.Height, WindowLayer.Cursor);
		cursor.Client.Blit(pointer, 0, 0, 0, 0, pointer.Width, pointer.Height);
		compositor.Add(cursor);
		compositor.Render();
		Assert.Equal(0xFFFFFFFFu, display.Frame.GetPixel(3, 8));
		Assert.Equal(0xFF345678u, display.Frame.GetPixel(15, 0));
		Assert.Null(compositor.HitTest(3, 8));
		compositor.Move(cursor, 39, 39);
		compositor.Render();
		Assert.Equal(0xFF345678u, display.Frame.GetPixel(3, 8));
		compositor.Move(cursor, -8, -12);
		compositor.Render();
		Assert.NotEqual(0xFF345678u, display.Frame.GetPixel(1, 8));
	}

	private sealed class TestDisplay : IDisplay
	{
		public int Width => 40;
		public int Height => 40;
		internal Surface Frame { get; } = new Surface(40, 40, 40);

		public void Present(Surface surface, Rectangle[] regions, int count)
		{
			for (var index = 0; index < count; index++)
			{
				var area = regions[index];
				Frame.Blit(surface, area.X, area.Y, area.X, area.Y, area.Width, area.Height);
			}
		}
	}
}
