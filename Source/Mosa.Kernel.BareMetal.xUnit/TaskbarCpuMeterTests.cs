// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class TaskbarCpuMeterTests
{
	[Theory]
	[InlineData(0, 0)]
	[InlineData(50, 11)]
	[InlineData(100, 22)]
	public void MeterFillMatchesUtilizationAndPercentageIsEmbedded(int percent, int filled)
	{
		var taskbar = Create();
		taskbar.SetCpuUsage(percent);
		var surface = taskbar.SurfaceWindow.Client;
		var green = 0;
		for (var y = 5; y < 27; y++)
			if (surface.GetPixel(196, y) == 0xFF35D06F)
				green++;
		Assert.Equal(filled, green);
		Assert.Equal(0xFF52647Au, surface.GetPixel(195, 4));
		Assert.Null(taskbar.HitWindow(220, 10));
		var smoothPixels = 0;
		for (var y = 10; y < 22; y++)
			for (var x = 196; x < 236; x++)
			{
				var pixel = surface.GetPixel(x, y);
				var red = (pixel >> 16) & 255;
				var blue = pixel & 255;
				if (red > 100 && red < 255 && blue > 120)
					smoothPixels++;
			}
		Assert.True(smoothPixels > 20, "Text must contain blended antialiased edge pixels, not enlarged bitmap blocks.");
	}

	[Fact]
	public void FontIncludesEveryPercentageCharacterAndFitsLargestValue()
	{
		var font = InterTaskbarFont.Create(14, 400);
		foreach (var character in "0123456789%-")
			Assert.Equal((int)character, font.GetGlyph(character).CodePoint);
		for (var percent = 0; percent <= 100; percent++)
			Assert.InRange(font.Measure(percent + "%"), 1, 40);
		var taskbar = Create();
		taskbar.SetCpuUsage(100);
		var surface = taskbar.SurfaceWindow.Client;
		for (var y = 4; y < 28; y++)
		{
			Assert.Equal(0xFF52647Au, surface.GetPixel(195, y));
			Assert.Equal(0xFF52647Au, surface.GetPixel(236, y));
		}
	}

	[Fact]
	public void UnknownUsageDoesNotShowFalseActivityAndInvalidSamplesAreRejected()
	{
		var taskbar = Create();
		taskbar.SetCpuUsage(null);
		Assert.Equal(0xFF182638u, taskbar.SurfaceWindow.Client.GetPixel(196, 26));
		Assert.Throws<ArgumentOutOfRangeException>(() => taskbar.SetCpuUsage(-1));
		Assert.Throws<ArgumentOutOfRangeException>(() => taskbar.SetCpuUsage(101));
		taskbar.SetCpuUsage(100);
		taskbar.SetCpuUsage(null);
		Assert.Equal(0xFF182638u, taskbar.SurfaceWindow.Client.GetPixel(196, 26));
	}

	private static Taskbar Create() => new Taskbar(new Compositor(new TestDisplay()), new GlyphCache(new EmptyGlyphs()), 0, 0, 240, 32);

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}

	private sealed class TestDisplay : IDisplay
	{
		public int Width => 240;
		public int Height => 32;
		public void Present(Surface surface, Rectangle[] regions, int count) { }
	}
}
