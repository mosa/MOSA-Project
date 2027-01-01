// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Mosa.Windows.Graphics;
using Path = Mosa.Windows.Graphics.Path;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsGradientPathTests
{
	[Fact]
	public void GradientPathUsesCoverageClippingAndSurfaceCoordinates()
	{
		var surface = new Surface(4, 2, 7);
		var canvas = new Canvas(surface, 8);
		var path = new Path(8);
		path.Rect(0.5f, 0, 3, 1);
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0xFFFF0000),
			new GradientStop(65536, 0xFF0000FF)
		});
		canvas.ClipRect(0, 0, 3, 2);
		canvas.FillPath(path, gradient, 0, 0, 2, 0);
		Assert.Equal(0x80800000u, surface.GetPixel(0, 0));
		Assert.Equal(0xFF800080u, surface.GetPixel(1, 0));
		Assert.Equal(0xFF0000FFu, surface.GetPixel(2, 0));
		Assert.Equal(0u, surface.GetPixel(3, 0));
		Assert.Equal(0u, surface.GetPixel(1, 1));
		Assert.Equal(new Rectangle(0, 0, 3, 1), canvas.Damage);
	}

	[Fact]
	public void RadialPathUsesCoverageClippingAndSurfaceCoordinates()
	{
		var surface = new Surface(5, 3, 8);
		var canvas = new Canvas(surface, 8);
		var path = new Path(8);
		path.Rect(0.5f, 0, 4, 2);
		var gradient = new RadialGradient(new[] { new GradientStop(0, 0xFFFF0000), new GradientStop(65536, 0xFF0000FF) });
		canvas.ClipRect(0, 0, 4, 2);
		canvas.FillPath(path, gradient, 1, 0, 2, 2);
		Assert.Equal(0x80400040u, surface.GetPixel(0, 0));
		Assert.Equal(0xFFFF0000u, surface.GetPixel(1, 0));
		Assert.Equal(0xFF800080u, surface.GetPixel(2, 0));
		Assert.Equal(0xFF0000FFu, surface.GetPixel(3, 0));
		Assert.Equal(0u, surface.GetPixel(4, 0));
		Assert.Equal(new Rectangle(0, 0, 4, 2), canvas.Damage);
		Assert.Throws<ArgumentOutOfRangeException>(() => canvas.FillPath(path, gradient, 0, 0, 0, 1));
	}

	[Fact]
	public void TransparentGradientDoesNotReportDamage()
	{
		var surface = new Surface(2, 2, 2);
		var canvas = new Canvas(surface, 8);
		var path = new Path(8);
		path.Rect(0, 0, 2, 2);
		var gradient = new LinearGradient(new[] { new GradientStop(0, 0), new GradientStop(65536, 0) });
		canvas.FillPath(path, gradient, 0, 0, 1, 0);
		Assert.False(canvas.HasDamage);
		Assert.Equal(0u, surface.GetPixel(0, 0));
		Assert.Throws<ArgumentException>(() => canvas.FillPath(path, gradient, 0, 0, 0, 0));
	}

	[Fact]
	public void AdaptiveCubicSubdividesCurvesButNotStraightLines()
	{
		var straight = new Path(8);
		straight.MoveTo(0, 0);
		straight.CubicTo(1, 0, 2, 0, 3, 0, 0.1f);
		Assert.Equal(1, straight.SegmentCount);
		var coarse = new Path(256);
		coarse.MoveTo(0, 0);
		coarse.CubicTo(0, 100, 100, 100, 100, 0, 4);
		var fine = new Path(256);
		fine.MoveTo(0, 0);
		fine.CubicTo(0, 100, 100, 100, 100, 0, 0.25f);
		Assert.True(coarse.SegmentCount > 1);
		Assert.True(fine.SegmentCount > coarse.SegmentCount);
	}

	[Fact]
	public void AdaptiveCubicDetectsBacktrackingAndCapacityBeforeMutation()
	{
		var path = new Path(1);
		path.MoveTo(0, 0);
		Assert.Throws<InvalidOperationException>(() => path.CubicTo(100, 0, -100, 0, 1, 0, 0.25f));
		Assert.Equal(0, path.SegmentCount);
		path.LineTo(1, 1);
		Assert.Equal(1, path.SegmentCount);
		Assert.Throws<ArgumentOutOfRangeException>(() => path.CubicTo(0, 0, 0, 0, 0, 0, float.NaN));
	}
}
