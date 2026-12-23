// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Mosa.Windows.Graphics;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsBlurTests
{
	[Fact]
	public void BlursPremultipliedImpulseWithinRegionAndPreservesPaddingAndNeighbors()
	{
		var surface = new Surface(5, 5, 8);
		surface.Fill(0, 0, 5, 5, 0xFF010203);
		surface.Fill(1, 1, 3, 3, 0);
		surface.SetPixel(2, 2, 0xFF800000);
		Blur.Box(surface, 1, 1, 3, 3, 1);
		for (var y = 1; y < 4; y++)
			for (var x = 1; x < 4; x++)
				Assert.Equal(0x1C0E0000u, surface.GetPixel(x, y));
		Assert.Equal(0xFF010203u, surface.GetPixel(0, 2));
		Assert.Equal(0xFF010203u, surface.GetPixel(4, 2));
	}

	[Fact]
	public void ConstantColorAndSinglePixelRemainUnchangedAcrossPasses()
	{
		var surface = new Surface(4, 4, 6);
		surface.Fill(0, 0, 4, 4, 0x80604020);
		Blur.Box(surface, 0, 0, 4, 4, 10, 3);
		Blur.Box(surface, 1, 1, 1, 1, 3, 2);
		for (var y = 0; y < 4; y++)
			for (var x = 0; x < 4; x++)
				Assert.Equal(0x80604020u, surface.GetPixel(x, y));
	}

	[Fact]
	public void GaussianImpulseIsSymmetricAndKeepsNeighborsUntouched()
	{
		var surface = new Surface(9, 9, 12);
		surface.Fill(0, 0, 9, 9, 0xFF010203);
		surface.Fill(1, 1, 7, 7, 0);
		surface.SetPixel(4, 4, 0xFF800000);
		Blur.Gaussian(surface, 1, 1, 7, 7, 3);
		Assert.Equal(0x29140000u, surface.GetPixel(4, 4));
		Assert.Equal(surface.GetPixel(3, 4), surface.GetPixel(5, 4));
		Assert.Equal(surface.GetPixel(4, 3), surface.GetPixel(4, 5));
		Assert.Equal(surface.GetPixel(3, 4), surface.GetPixel(4, 3));
		Assert.True(surface.GetPixel(3, 4) > surface.GetPixel(2, 4));
		Assert.Equal(0xFF010203u, surface.GetPixel(0, 4));
		Assert.Equal(0xFF010203u, surface.GetPixel(8, 4));
	}

	[Fact]
	public void GaussianPreservesConstantAndRejectsInvalidInput()
	{
		var surface = new Surface(3, 3, 5);
		surface.Fill(0, 0, 3, 3, 0x80604020);
		Blur.Gaussian(surface, 0, 0, 3, 3, 12);
		Assert.Equal(0x80604020u, surface.GetPixel(1, 1));
		Blur.Gaussian(surface, 1, 1, 1, 1, 0);
		Assert.Throws<ArgumentOutOfRangeException>(() => Blur.Gaussian(surface, -1, 0, 2, 2, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => Blur.Gaussian(surface, 0, 0, 3, 3, 129));
	}

	[Fact]
	public void RejectsInvalidRegionsAndParameters()
	{
		var surface = new Surface(2, 2, 2);
		Assert.Throws<ArgumentOutOfRangeException>(() => Blur.Box(surface, -1, 0, 2, 2, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => Blur.Box(surface, 0, 0, 3, 2, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => Blur.Box(surface, 0, 0, 2, 2, 1025));
		Assert.Throws<ArgumentOutOfRangeException>(() => Blur.Box(surface, 0, 0, 2, 2, 1, 0));
	}
}
