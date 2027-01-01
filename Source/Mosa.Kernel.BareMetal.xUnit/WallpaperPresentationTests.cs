// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WallpaperPresentationTests
{
	[Fact]
	public void StartupBackgroundUsesOpaqueLightingColorsAcrossEveryRow()
	{
		var surface = new Surface(5, 3, 7);
		WallpaperPresentation.FillStartup(surface);
		foreach (var x in new[] { 0, 2, 4 })
		{
			Assert.Equal(0xFF01052Cu, surface.GetPixel(x, 0));
			Assert.Equal(0xFF00163Du, surface.GetPixel(x, 1));
			Assert.Equal(0xFF00284Eu, surface.GetPixel(x, 2));
		}
		var single = new Surface(1, 1, 1);
		WallpaperPresentation.FillStartup(single);
		Assert.Equal(0xFF01052Cu, single.GetPixel(0, 0));
		Assert.Throws<ArgumentNullException>(() => WallpaperPresentation.FillStartup(null));
	}

	[Fact]
	public void RepeatedResizesKeepTheExistingWallpaperAndRespectStride()
	{
		var original = new Surface(4, 3, 7);
		for (var y = 0; y < 3; y++)
			for (var x = 0; x < 4; x++)
				original.SetPixel(x, y, 0xFF000000u | (uint)(y * 4 + x));
		var current = original;
		foreach (var size in new[] { (8, 6), (4, 3), (12, 9), (4, 3) })
		{
			var next = new Surface(size.Item1, size.Item2, size.Item1 + 2);
			WallpaperPresentation.Scale(current, next);
			for (var y = 0; y < next.Height; y++)
				for (var x = 0; x < next.Width; x++)
					Assert.Equal(original.GetPixel(x * 4 / next.Width, y * 3 / next.Height), next.GetPixel(x, y));
			current = next;
		}
	}

	[Fact]
	public void DisplayResizePreservesTemporaryArtworkWhileReplacementIsPending()
	{
		var display = new ResizableDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 4, 3, 0xFF4488CC);
		compositor.Background.SetPixel(0, 0, 0xFFFFCC88);
		var previous = compositor.Background;
		display.Width = 6;
		display.Height = 5;
		compositor.ResizeDisplay();
		WallpaperPresentation.Scale(previous, compositor.Background);
		compositor.Render();
		for (var y = 0; y < 5; y++)
			for (var x = 0; x < 6; x++)
				Assert.Equal(previous.GetPixel(x * 4 / 6, y * 3 / 5), display.Frame.GetPixel(x, y));
	}

	private sealed class ResizableDisplay : IDisplay
	{
		public int Width { get; set; } = 4;
		public int Height { get; set; } = 3;
		public Surface Frame { get; private set; }
		public void Present(Surface surface, Rectangle[] regions, int count) => Frame = surface;
	}

	[Fact]
	public void ScalingRejectsAliasingAndNullSurfaces()
	{
		var surface = new Surface(1, 1, 1);
		Assert.Throws<ArgumentException>(() => WallpaperPresentation.Scale(surface, surface));
		Assert.Throws<ArgumentNullException>(() => WallpaperPresentation.Scale(null, surface));
		Assert.Throws<ArgumentNullException>(() => WallpaperPresentation.Scale(surface, null));
	}
}
