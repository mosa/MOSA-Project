// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Mosa.Windows.Graphics;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsRadialGradientTests
{
	[Fact]
	public void SamplesMultiStopEllipseAndClipsRegion()
	{
		var gradient = new RadialGradient(new[]
		{
			new GradientStop(0, 0xFFFFFFFF),
			new GradientStop(32768, 0xFFFF0000),
			new GradientStop(65536, 0xFF000000)
		});
		var surface = new Surface(7, 5, 9);
		surface.Fill(0, 0, 7, 5, 0xFF123456);
		gradient.Fill(surface, 0, 0, 6, 5, 2, 2, 4, 2);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(2, 2));
		Assert.Equal(0xFFFF0000u, surface.GetPixel(4, 2));
		Assert.Equal(0xFFFF0000u, surface.GetPixel(2, 3));
		Assert.Equal(0xFF000000u, surface.GetPixel(2, 4));
		Assert.Equal(0xFF123456u, surface.GetPixel(6, 2));
	}

	[Fact]
	public void CompositesAlphaAndRejectsInvalidRadii()
	{
		var gradient = new RadialGradient(new[] { new GradientStop(0, 0x80800000), new GradientStop(65536, 0x80800000) });
		var surface = new Surface(1, 1, 1);
		surface.Fill(0, 0, 1, 1, 0xFF0000FF);
		gradient.Fill(surface, 0, 0, 1, 1, 0, 0, 1, 1);
		Assert.Equal(0xFF80007Fu, surface.GetPixel(0, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => gradient.Fill(surface, 0, 0, 1, 1, 0, 0, 0, 1));
	}

	[Fact]
	public void AdditiveLightingClampsAndRespectsClippingAndStride()
	{
		var surface = new Surface(4, 3, 7);
		surface.Fill(0, 0, 4, 3, 0xFF2040F0);
		Lighting.Radial(surface, 0, 1, 2, 2, 0x80404020, additive: true);
		Assert.Equal(0xFF6080FFu, surface.GetPixel(0, 1));
		Assert.Equal(0xFF2040F0u, surface.GetPixel(2, 1));
		Assert.Equal(0xFF2040F0u, surface.GetPixel(3, 0));
		Assert.True(surface.IsOpaque);
	}

	[Fact]
	public void DropShadowBlursAlphaAndClipsPaddedSurface()
	{
		var surface = new Surface(4, 4, 7);
		surface.Fill(0, 0, 4, 4, 0xFFFFFFFF);
		var mask = new Surface(1, 1, 2);
		mask.SetPixel(0, 0, 0xFFFFFFFF);
		Lighting.DropShadow(surface, mask, 0, 0, 1, 1, 0, 0, 0x80000000, 1, 1);
		Assert.Equal(0xFFF1F1F1u, surface.GetPixel(0, 0));
		Assert.Equal(0xFFF1F1F1u, surface.GetPixel(1, 1));
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(2, 1));
		Assert.True(surface.IsOpaque);
	}

	[Fact]
	public void DropShadowUsesMaskAlphaAndValidatesRegion()
	{
		var surface = new Surface(2, 1, 3);
		surface.SetPixel(0, 0, 0x80000080);
		surface.SetPixel(1, 0, 0xFF0000FF);
		Lighting.DropShadow(surface, surface, 0, 0, 1, 1, 1, 0, 0x80800000, 0);
		Assert.Equal(0xFF4000BFu, surface.GetPixel(1, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => Lighting.DropShadow(surface, surface, 1, 0, 2, 1, 0, 0, 0, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => Lighting.DropShadow(surface, surface, 0, 0, 1, 1, 0, 0, 0, -1));
	}

	[Fact]
	public void EdgeGlowOmitsOpaqueMaskInteriorAndSupportsAliasing()
	{
		var surface = new Surface(5, 5, 7);
		surface.SetPixel(2, 2, 0xFFFFFFFF);
		Lighting.EdgeGlow(surface, surface, 2, 2, 1, 1, 2, 2, 0x80800000, 1, 1);
		Assert.Equal(0xFFFFFFFFu, surface.GetPixel(2, 2));
		Assert.Equal(0x0E0E0000u, surface.GetPixel(1, 1));
		Assert.Equal(0u, surface.GetPixel(0, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => Lighting.EdgeGlow(surface, surface, 0, 0, 1, 1, 0, 0, 0, 1, 0));
	}
}
