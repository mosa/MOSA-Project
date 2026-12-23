// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Mosa.Windows.Graphics;

namespace Mosa.UnitTests;

public static class WindowsLinearGradientTests
{
	[MosaUnitTest]
	public static bool ClippedFill()
	{
		var surface = new Surface(4, 3, 7);
		surface.Fill(0, 0, 4, 3, 0xFF123456);
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0xFF000000),
			new GradientStop(65536, 0xFFFFFFFF)
		});
		gradient.Fill(surface, -1, 0, 4, 2, 0, 0, 2, 2);
		return surface.GetPixel(0, 0) == 0xFF000000
			&& surface.GetPixel(1, 0) == 0xFF404040
			&& surface.GetPixel(2, 0) == 0xFF808080
			&& surface.GetPixel(1, 1) == 0xFF808080
			&& surface.GetPixel(3, 0) == 0xFF123456
			&& surface.GetPixel(0, 2) == 0xFF123456;
	}

	[MosaUnitTest]
	public static bool GradientPathAndAdaptiveCubic()
	{
		var surface = new Surface(4, 2, 7);
		var canvas = new Canvas(surface, 64);
		var path = new Mosa.Windows.Graphics.Path(64);
		path.Rect(0.5f, 0, 3, 1);
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0xFFFF0000),
			new GradientStop(65536, 0xFF0000FF)
		});
		canvas.ClipRect(0, 0, 3, 2);
		canvas.FillPath(path, gradient, 0, 0, 2, 0);
		path.Clear();
		path.MoveTo(0, 0);
		path.CubicTo(0, 10, 10, 10, 10, 0, 0.25f);
		return path.SegmentCount > 1
			&& surface.GetPixel(0, 0) == 0x80800000
			&& surface.GetPixel(1, 0) == 0xFF800080
			&& surface.GetPixel(2, 0) == 0xFF0000FF
			&& surface.GetPixel(3, 0) == 0;
	}

	[MosaUnitTest]
	public static bool BlurRegion()
	{
		var surface = new Surface(5, 5, 8);
		surface.Fill(0, 0, 5, 5, 0xFF010203);
		surface.Fill(1, 1, 3, 3, 0);
		surface.SetPixel(2, 2, 0xFF800000);
		Blur.Box(surface, 1, 1, 3, 3, 1);
		return surface.GetPixel(1, 1) == 0x1C0E0000
			&& surface.GetPixel(2, 2) == 0x1C0E0000
			&& surface.GetPixel(3, 3) == 0x1C0E0000
			&& surface.GetPixel(0, 2) == 0xFF010203;
	}

	[MosaUnitTest]
	public static bool GaussianBlurRegion()
	{
		var surface = new Surface(9, 9, 12);
		surface.Fill(0, 0, 9, 9, 0xFF010203);
		surface.Fill(1, 1, 7, 7, 0);
		surface.SetPixel(4, 4, 0xFF800000);
		Blur.Gaussian(surface, 1, 1, 7, 7, 3);
		return surface.GetPixel(4, 4) == 0x29140000
			&& surface.GetPixel(3, 4) == surface.GetPixel(5, 4)
			&& surface.GetPixel(3, 4) == surface.GetPixel(4, 3)
			&& surface.GetPixel(0, 4) == 0xFF010203;
	}

	[MosaUnitTest(1, 1)]
	[MosaUnitTest(2, 2)]
	[MosaUnitTest(3, 3)]
	[MosaUnitTest(0, 2)]
	public static uint BlurPixel(int x, int y)
	{
		var surface = new Surface(5, 5, 8);
		surface.Fill(0, 0, 5, 5, 0xFF010203);
		surface.Fill(1, 1, 3, 3, 0);
		surface.SetPixel(2, 2, 0xFF800000);
		Blur.Box(surface, 1, 1, 3, 3, 1);
		return surface.GetPixel(x, y);
	}

	[MosaUnitTest]
	public static bool RadialAndDither()
	{
		var stops = new[] { new GradientStop(0, 0xFF000000), new GradientStop(65536, 0xFFFFFFFF) };
		var radial = new RadialGradient(stops);
		var surface = new Surface(5, 5, 7);
		radial.Fill(surface, 0, 0, 5, 5, 2, 2, 2, 2);
		var gradient = new LinearGradient(new[] { new GradientStop(0, 0), new GradientStop(65536, 0x01010101) });
		var count = 0;
		for (var y = 0; y < 4; y++)
			for (var x = 0; x < 4; x++)
				if (gradient.SampleDithered(32768, x, y) != 0)
					count++;
		return surface.GetPixel(2, 2) == 0xFF000000
			&& surface.GetPixel(3, 2) == 0xFF808080
			&& surface.GetPixel(4, 2) == 0xFFFFFFFF && count == 8;
	}

	[MosaUnitTest]
	public static bool RadialPath()
	{
		var surface = new Surface(5, 2, 8);
		var canvas = new Canvas(surface, 8);
		var path = new Mosa.Windows.Graphics.Path(8);
		path.Rect(0.5f, 0, 4, 1);
		var gradient = new RadialGradient(new[] { new GradientStop(0, 0xFFFF0000), new GradientStop(65536, 0xFF0000FF) });
		canvas.ClipRect(0, 0, 4, 2);
		canvas.FillPath(path, gradient, 1, 0, 2, 2);
		return surface.GetPixel(0, 0) == 0x80400040 && surface.GetPixel(1, 0) == 0xFFFF0000
			&& surface.GetPixel(2, 0) == 0xFF800080 && surface.GetPixel(3, 0) == 0xFF0000FF
			&& surface.GetPixel(4, 0) == 0;
	}

	[MosaUnitTest]
	public static bool AdditiveLighting()
	{
		var surface = new Surface(4, 3, 7);
		surface.Fill(0, 0, 4, 3, 0xFF2040F0);
		Lighting.Radial(surface, 0, 1, 2, 2, 0x80404020, additive: true);
		return surface.GetPixel(0, 1) == 0xFF6080FF
			&& surface.GetPixel(2, 1) == 0xFF2040F0 && surface.IsOpaque;
	}

	[MosaUnitTest]
	public static bool DropShadow()
	{
		var surface = new Surface(5, 5, 7);
		surface.Fill(0, 0, 5, 5, 0xFFFFFFFF);
		var mask = new Surface(1, 1, 1);
		mask.SetPixel(0, 0, 0xFFFFFFFF);
		Lighting.DropShadow(surface, mask, 0, 0, 1, 1, 2, 2, 0x80000000, 1, 1);
		return surface.GetPixel(2, 2) == 0xFFF1F1F1
			&& surface.GetPixel(1, 1) == 0xFFF1F1F1
			&& surface.GetPixel(0, 0) == 0xFFFFFFFF;
	}

	[MosaUnitTest]
	public static bool EdgeGlow()
	{
		var surface = new Surface(5, 5, 7);
		surface.SetPixel(2, 2, 0xFFFFFFFF);
		Lighting.EdgeGlow(surface, surface, 2, 2, 1, 1, 2, 2, 0x80800000, 1, 1);
		return surface.GetPixel(2, 2) == 0xFFFFFFFF && surface.GetPixel(1, 1) == 0x0E0E0000
			&& surface.GetPixel(0, 0) == 0;
	}
}
