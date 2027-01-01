// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class MandelbrotAppTests
{
	[Theory]
	[InlineData(128, 128, -1.25, -0.75)]
	[InlineData(0, 0, -2.75, -2.25)]
	[InlineData(192, 64, -0.5, -1.5)]
	public void ZoomCentersTheClickedPointAndHalvesTheSpan(int x, int y, double expectedReal, double expectedImaginary)
	{
		double real = -2, imaginary = -1.5, span = 3;
		MandelbrotApp.Zoom(ref real, ref imaginary, ref span, x, y, 256);
		Assert.Equal(expectedReal, real, 10);
		Assert.Equal(expectedImaginary, imaginary, 10);
		Assert.Equal(1.5, span, 10);
	}

	[Fact]
	public void ZoomedCalculationUsesTheSelectedRegion()
	{
		var original = new uint[256 * 256];
		var zoomed = new uint[256 * 256];
		StressTestApp.GenerateMandelbrotRow(original, 64);
		StressTestApp.GenerateMandelbrotRow(zoomed, 0, -1.25, -0.75, 1.5);
		Assert.Equal(original[64 * 256 + 64], zoomed[0]);
		Assert.Equal(original[64 * 256 + 128], zoomed[128]);
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(160, 160)]
	[InlineData(400, 456)]
	public void EmptyViewerRendersAndRejectsZoomUntilAnImageIsReady(int width, int height)
	{
		var app = new MandelbrotApp();
		var surface = new Surface(width, height, width);
		app.Render(surface, new GlyphCache(new EmptyGlyphs()));
		Assert.False(app.Click(width / 2, height / 2, width, height));
	}

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}
}
