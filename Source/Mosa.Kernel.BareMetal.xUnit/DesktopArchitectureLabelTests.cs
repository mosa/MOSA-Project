// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Misc;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class DesktopArchitectureLabelTests
{
	[Theory]
	[InlineData(PlatformArchitecture.X86, "x86")]
	[InlineData(PlatformArchitecture.X64, "x64")]
	[InlineData(PlatformArchitecture.ARM32, "ARM32")]
	[InlineData(PlatformArchitecture.ARM64, "ARM64")]
	[InlineData(PlatformArchitecture.RISCV64, "RISC-V 64")]
	[InlineData(PlatformArchitecture.None, "Unknown")]
	public void LabelUsesPlatformAndTranslucentGlyphs(PlatformArchitecture architecture, string text)
	{
		var font = InterArchitectureFont.Create(43, 400);
		var label = DesktopArchitectureLabel.Create(architecture);
		var expected = new Surface(font.Measure(text), DesktopArchitectureLabel.Height, font.Measure(text));
		font.Draw(expected, text, 0, font.Ascent, 0x80606060, new Rectangle(0, 0, expected.Width, expected.Height));

		Assert.Equal(8, label.X);
		Assert.Equal(4, label.Y);
		Assert.Equal(font.Ascent + font.Descent, label.Client.Height);
		Assert.False(label.AcceptsInput);
		foreach (var character in text)
			Assert.Equal((int)character, font.GetGlyph(character).CodePoint);
		var coloredPixels = 0;
		var antialiasedPixels = 0;
		for (var y = 0; y < expected.Height; y++)
			for (var x = 0; x < expected.Width; x++)
			{
				var pixel = label.Client.GetPixel(x, y);
				Assert.Equal(expected.GetPixel(x, y), pixel);
				var alpha = pixel >> 24;
				Assert.True(alpha <= 128);
				if (alpha > 0) coloredPixels++;
				if (alpha > 0 && alpha < 128) antialiasedPixels++;
			}
		Assert.True(coloredPixels > 200);
		Assert.True(antialiasedPixels > 0);
	}

	[Fact]
	public void LabelBlendsWithWallpaperRemainsBehindWindowsAndFollowsResize()
	{
		var display = new ResizableDisplay();
		var compositor = new Compositor(display);
		var label = DesktopArchitectureLabel.Create(PlatformArchitecture.X64);
		compositor.Add(label);
		var x = 0;
		var y = 0;
		while (label.Client.GetPixel(x, y) != 0x80606060u)
		{
			x++;
			if (x == label.Client.Width) { x = 0; y++; }
			Assert.True(y < label.Client.Height);
		}
		compositor.Render();
		Assert.Equal(0xFF606060u, display.Frame.GetPixel(label.X + x, label.Y + y));
		Assert.Null(compositor.HitTest(label.X + x, label.Y + y));

		compositor.Background.Fill(0, 0, display.Width, display.Height, 0xFFFFFFFF);
		compositor.Invalidate(new Rectangle(0, 0, display.Width, display.Height));
		compositor.Render();
		Assert.Equal(0xFFDFDFDFu, display.Frame.GetPixel(label.X + x, label.Y + y));

		var cover = new Window("cover", label.X, label.Y, label.Client.Width, label.Client.Height);
		cover.Client.Fill(0, 0, cover.Client.Width, cover.Client.Height, 0xFF112233);
		compositor.Add(cover);
		compositor.Render();
		Assert.Equal(0xFF112233u, display.Frame.GetPixel(label.X + x, label.Y + y));
		Assert.Same(cover, compositor.HitTest(label.X + x, label.Y + y));
		compositor.Remove(cover);

		display.Width = 640;
		compositor.ResizeDisplay();
		compositor.Render();
		Assert.Equal(8, label.X);
		Assert.Equal(0xFF606060u, display.Frame.GetPixel(label.X + x, label.Y + y));
	}

	private sealed class ResizableDisplay : IDisplay
	{
		public int Width { get; set; } = 320;
		public int Height => 240;
		public Surface Frame { get; private set; }
		public void Present(Surface surface, Rectangle[] regions, int count) => Frame = surface;
	}
}
