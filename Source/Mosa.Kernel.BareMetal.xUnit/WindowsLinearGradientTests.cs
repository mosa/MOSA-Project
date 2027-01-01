// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Mosa.Windows.Graphics;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsLinearGradientTests
{
	[Fact]
	public void SamplesStopsAndInterpolatesPremultipliedChannels()
	{
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0x00000000),
			new GradientStop(32768, 0x80800000),
			new GradientStop(65536, 0xFFFFFFFF)
		});

		Assert.Equal(0u, gradient.Sample(-1));
		Assert.Equal(0x40400000u, gradient.Sample(16384));
		Assert.Equal(0x80800000u, gradient.Sample(32768));
		Assert.Equal(0xC0C08080u, gradient.Sample(49152));
		Assert.Equal(0xFFFFFFFFu, gradient.Sample(65537));
	}

	[Fact]
	public void CopiesStopsAndRejectsInvalidInput()
	{
		var stops = new[] { new GradientStop(0, 0xFF000000), new GradientStop(65536, 0xFFFFFFFF) };
		var gradient = new LinearGradient(stops);
		stops[0] = new GradientStop(0, 0xFFFFFFFF);
		Assert.Equal(0xFF000000u, gradient.Sample(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => new GradientStop(65537, 0));
		Assert.Throws<ArgumentException>(() => new GradientStop(0, 0x00800000));
		Assert.Throws<ArgumentException>(() => new LinearGradient(new[] { stops[0], stops[0] }));
		Assert.Throws<ArgumentException>(() => gradient.Fill(new Surface(1, 1, 1), 0, 0, 1, 1, 0, 0, 0, 0));
	}

	[Fact]
	public void FillsClippedPaddedSurfaceAlongArbitraryDirection()
	{
		var surface = new Surface(4, 3, 7);
		surface.Fill(0, 0, 4, 3, 0xFF123456);
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0xFF000000),
			new GradientStop(65536, 0xFFFFFFFF)
		});

		gradient.Fill(surface, -1, 0, 4, 2, 0, 0, 2, 2);

		Assert.Equal(0xFF000000u, surface.GetPixel(0, 0));
		Assert.Equal(0xFF404040u, surface.GetPixel(1, 0));
		Assert.Equal(0xFF808080u, surface.GetPixel(2, 0));
		Assert.Equal(0xFF808080u, surface.GetPixel(1, 1));
		Assert.Equal(0xFF123456u, surface.GetPixel(3, 0));
		Assert.Equal(0xFF123456u, surface.GetPixel(0, 2));
	}

	[Fact]
	public void FillCompositesTranslucentColorsAndIsDeterministic()
	{
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0x80800000),
			new GradientStop(65536, 0x80800000)
		});
		var first = new Surface(2, 1, 4);
		var second = new Surface(2, 1, 2);
		first.Fill(0, 0, 2, 1, 0xFF0000FF);
		second.Fill(0, 0, 2, 1, 0xFF0000FF);

		gradient.Fill(first, 0, 0, 2, 1, 0, 0, 1, 0);
		gradient.Fill(second, 0, 0, 2, 1, 0, 0, 1, 0);

		Assert.Equal(0xFF80007Fu, first.GetPixel(0, 0));
		Assert.Equal(first.GetPixel(0, 0), second.GetPixel(0, 0));
		Assert.Equal(first.GetPixel(1, 0), second.GetPixel(1, 0));
	}

	[Fact]
	public void DitheringDistributesHalfStepDeterministicallyAndPreservesPremultiplication()
	{
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0),
			new GradientStop(65536, 0x01010101)
		});
		var count = 0;
		for (var y = 0; y < 4; y++)
			for (var x = 0; x < 4; x++)
			{
				var color = gradient.SampleDithered(32768, x, y);
				Assert.True(color == 0 || color == 0x01010101);
				Assert.Equal(color, gradient.SampleDithered(32768, x + 4, y + 4));
				if (color != 0) count++;
			}
		Assert.Equal(8, count);
		Assert.Equal(0u, gradient.SampleDithered(0, 0, 0));
		Assert.Equal(0x01010101u, gradient.SampleDithered(65536, 0, 0));
	}

	[Fact]
	public void DitheredPathMatchesGradientSamplingOnPaddedSurface()
	{
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0xFF000000),
			new GradientStop(65536, 0xFF010101)
		});
		var surface = new Surface(6, 4, 9);
		var path = new Mosa.Windows.Graphics.Path(8);
		path.MoveTo(1, 0);
		path.LineTo(5, 0);
		path.LineTo(5, 4);
		path.LineTo(1, 4);
		path.Close();
		new Canvas(surface).FillPath(path, gradient, 0, 0, 8, 0, dither: true);
		for (var y = 0; y < 4; y++)
			for (var x = 0; x < 6; x++)
				Assert.Equal(x >= 1 && x < 5 ? gradient.SampleDithered(x * 8192, x, y) : 0u, surface.GetPixel(x, y));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void VerticalFillMatchesPerPixelSamplingWithClippingAndAlpha(bool dither)
	{
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0x80000000),
			new GradientStop(65536, 0x80808080)
		});
		var surface = new Surface(7, 5, 9);
		surface.Fill(0, 0, 7, 5, 0xFF0000FF);
		gradient.Fill(surface, 1, 0, 5, 5, 2, 1, 2, 3, dither);
		for (var y = 0; y < 5; y++)
			for (var x = 0; x < 7; x++)
			{
				var position = Math.Max(0, Math.Min(65536, (y - 1) * 32768));
				var color = dither ? gradient.SampleDithered(position, x, y) : gradient.Sample(position);
				var expected = x >= 1 && x < 6 ? Color32.SourceOver(color, 0xFF0000FF) : 0xFF0000FF;
				Assert.Equal(expected, surface.GetPixel(x, y));
			}
	}
}
