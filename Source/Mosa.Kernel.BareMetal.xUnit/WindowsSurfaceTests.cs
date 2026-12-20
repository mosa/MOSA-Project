// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsSurfaceTests
{
	[Fact]
	public void FillClipsAndHandlesCoordinateOverflow()
	{
		var surface = new Surface(3, 2, 5);
		surface.Fill(-1, -1, 3, 3, 42);
		surface.Fill(int.MaxValue, 0, int.MaxValue, 1, 99);

		Assert.Equal(42u, surface.GetPixel(0, 0));
		Assert.Equal(42u, surface.GetPixel(1, 1));
		Assert.Equal(0u, surface.GetPixel(2, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => surface.GetPixel(3, 0));
	}

	[Fact]
	public void BlendFillClipsAndUsesPremultipliedSourceOver()
	{
		var surface = new Surface(3, 2, 5);
		surface.Fill(0, 0, 3, 2, 0xFF0000FF);
		surface.BlendFill(-1, 0, 3, 1, 0x80008000);
		surface.BlendFill(int.MaxValue, 0, int.MaxValue, 1, 0xFFFFFFFF);
		surface.BlendFill(2, 0, 1, 1, 0);
		Assert.Equal(0xFF00807Fu, surface.GetPixel(0, 0));
		Assert.Equal(0xFF00807Fu, surface.GetPixel(1, 0));
		Assert.Equal(0xFF0000FFu, surface.GetPixel(2, 0));
		Assert.Equal(0xFF0000FFu, surface.GetPixel(0, 1));
		surface.BlendFill(0, 0, 3, 2, 0xFFFFFFFF);
		Assert.True(surface.IsOpaque);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(2, 1));
	}

	[Fact]
	public void CopyHandlesOverlappingRowsAndColumns()
	{
		var surface = new Surface(4, 3, 6);
		for (var y = 0; y < 3; y++)
			for (var x = 0; x < 4; x++)
				surface.SetPixel(x, y, (uint)(y * 4 + x));

		surface.Copy(0, 0, 1, 1, 3, 2);

		Assert.Equal(0u, surface.GetPixel(1, 1));
		Assert.Equal(2u, surface.GetPixel(3, 1));
		Assert.Equal(4u, surface.GetPixel(1, 2));
		Assert.Equal(6u, surface.GetPixel(3, 2));
		Assert.Throws<ArgumentOutOfRangeException>(() => surface.Copy(0, 0, 3, 0, 2, 1));
	}

	[Fact]
	public void InvalidDimensionsAreRejected()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new Surface(4, 1, 3));
		Assert.Throws<ArgumentOutOfRangeException>(() => new Surface(1, int.MaxValue, 2));
	}

	[Fact]
	public void BlitClipsAndUsesPremultipliedAlpha()
	{
		var source = new Surface(3, 1, 4);
		var destination = new Surface(2, 1, 3);
		source.SetPixel(0, 0, 0xFFFF0000);
		source.SetPixel(1, 0, 0x80008000);
		source.SetPixel(2, 0, 0);
		destination.Fill(0, 0, 2, 1, 0xFF0000FF);

		destination.Blit(source, 0, 0, -1, 0, 3, 1);

		Assert.Equal(0xFF00807Fu, destination.GetPixel(0, 0));
		Assert.Equal(0xFF0000FFu, destination.GetPixel(1, 0));
		Assert.Throws<ArgumentException>(() => destination.Blit(destination, 0, 0, 0, 0, 1, 1));
	}

	[Fact]
	public void RgbFormatValidatesAndConvertsChannelOrder()
	{
		var format = new RgbPixelFormat(0, 8, 8, 8, 16, 8);
		Assert.Equal(0x00332211u, format.Convert(0xFF112233));
		var reduced = new RgbPixelFormat(11, 5, 5, 6, 0, 5);
		Assert.Equal(0x0000FFFFu, reduced.Convert(0xFFFFFFFF));
		Assert.Throws<ArgumentException>(() => new RgbPixelFormat(0, 8, 4, 8, 16, 8));
		Assert.Throws<ArgumentOutOfRangeException>(() => new RgbPixelFormat(31, 8, 8, 8, 16, 8));
	}

	[Fact]
	public void BackgroundGradientsHaveExpectedEndpoints()
	{
		var surface = new Surface(5, 3, 5);
		Backgrounds.FillLinear(surface, 0xFF000000, 0xFFFFFFFF, false);
		Assert.Equal(0xFF000000u, surface.GetPixel(0, 1));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(4, 1));
		Assert.Equal(0xFF7F7F7Fu, surface.GetPixel(2, 1));
		Backgrounds.FillRadial(surface, 2, 1, 2, 0xFF000000, 0xFFFFFFFF);
		Assert.Equal(0xFF000000u, surface.GetPixel(2, 1));
		Assert.Equal(0xFF7F7F7Fu, surface.GetPixel(3, 1));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(0, 1));
	}

	[Fact]
	public void LinearFramebufferLayoutHandlesPaddingAndRejectsOverflow()
	{
		var format = new RgbPixelFormat(16, 8, 8, 8, 0, 8);
		var layout = new LinearFramebufferLayout(3, 2, 16, format);
		Assert.Equal(24u, layout.GetOffset(2, 1));
		Assert.Equal(32u, layout.ByteLength);
		Assert.Throws<ArgumentOutOfRangeException>(() => layout.GetOffset(3, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => new LinearFramebufferLayout(3, 2, 11, format));
		Assert.Throws<ArgumentOutOfRangeException>(() => new LinearFramebufferLayout(1, int.MaxValue, 4, format));
		Assert.Throws<ArgumentException>(() => new LinearFramebufferLayout(1, 1, 4, default));
	}
}
