// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Mosa.Windows.Graphics;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsColorTests
{
	[Fact]
	public void PremultiplyOpacityAndInterpolationUseRoundedChannels()
	{
		Assert.Equal(0x80804000u, Color32.FromArgb(128, 255, 128, 0));
		Assert.Equal(0x40402000u, Color32.Opacity(0x80804000, 128));
		Assert.Equal(0x80804000u, Color32.Interpolate(0, 0xFFFF8000, 32768));
		Assert.Throws<ArgumentOutOfRangeException>(() => Color32.Interpolate(0, 0, -1));
	}

	[Fact]
	public void SourceOverMatchesSurfaceAndHandlesTransparentDestinations()
	{
		Assert.Equal(0x80800000u, Color32.SourceOver(0x80800000, 0));
		Assert.Equal(0xFF80007Fu, Color32.SourceOver(0x80800000, 0xFF0000FF));
		Assert.Equal(0xC0800040u, Color32.SourceOver(0x80800000, 0x80000080));
		var surface = new Surface(1, 1, 1);
		surface.SetPixel(0, 0, 0x80000080);
		surface.BlendFill(0, 0, 1, 1, 0x80800000);
		Assert.Equal(Color32.SourceOver(0x80800000, 0x80000080), surface.GetPixel(0, 0));
	}

	[Fact]
	public void AddAndModulatePreservePremultipliedRepresentation()
	{
		Assert.Equal(0xFFFF8080u, Color32.Add(0x80804000, 0x80804080));
		Assert.Equal(0x40402000u, Color32.Modulate(0x80804000, 0x80808080));
	}
}
