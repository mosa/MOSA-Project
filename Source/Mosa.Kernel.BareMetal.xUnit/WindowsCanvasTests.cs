// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Mosa.Windows.Graphics;
using Path = Mosa.Windows.Graphics.Path;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsCanvasTests
{
	[Fact]
	public void IntegerRectMatchesGoldenImage()
	{
		var surface = new Surface(3, 3, 3);
		var canvas = new Canvas(surface, 8);
		var path = new Path(8);
		path.Rect(1, 1, 1, 1);
		canvas.FillPath(path, new Paint(0xFFFFFFFF));
		AssertGolden("integer rect", "000000/00FF00/000000", surface);
		Assert.Equal(new Rectangle(1, 1, 1, 1), canvas.Damage);
	}

	[Fact]
	public void FractionalRectMatchesGoldenImageAndReportsDamage()
	{
		var surface = new Surface(4, 4, 4);
		var canvas = new Canvas(surface, 16);
		var path = new Path(8);
		path.Rect(0.25f, 0.25f, 2.5f, 2.5f);

		canvas.FillPath(path, new Paint(0xFFFFFFFF));

		AssertGolden("fractional rect", "8FBF8F00/BFFFBF00/8FBF8F00/00000000", surface);
		Assert.Equal(new Rectangle(0, 0, 3, 3), canvas.Damage);
	}

	[Fact]
	public void RoundedRectAndCircleMatchGoldenImages()
	{
		var rounded = new Surface(6, 6, 6);
		var roundedCanvas = new Canvas(rounded, 64);
		var roundedPath = new Path(64);
		roundedPath.RoundedRect(0, 0, 6, 6, 2);
		roundedCanvas.FillPath(roundedPath, new Paint(0xFFFFFFFF));
		AssertGolden("rounded rect", "4FE7FFFFE74F/E7FFFFFFFFE7/FFFFFFFFFFFF/FFFFFFFFFFFF/E7FFFFFFFFE7/4FE7FFFFE74F", rounded);
		Assert.Equal(new Rectangle(0, 0, 6, 6), roundedCanvas.Damage);

		var fractionalRounded = new Surface(6, 6, 6);
		var fractionalRoundedCanvas = new Canvas(fractionalRounded, 64);
		var fractionalRoundedPath = new Path(64);
		fractionalRoundedPath.RoundedRect(0.5f, 0.5f, 5, 5, 2);
		fractionalRoundedCanvas.FillPath(fractionalRoundedPath, new Paint(0xFFFFFFFF));
		AssertGolden("fractional rounded rect", "00357C7C3500/35FBFFFFFB35/7CFFFFFFFF7C/7CFFFFFFFF7C/35FBFFFFFB35/00357C7C3500", fractionalRounded);
		Assert.Equal(new Rectangle(0, 0, 6, 6), fractionalRoundedCanvas.Damage);

		var circle = new Surface(7, 7, 7);
		var circleCanvas = new Canvas(circle, 64);
		var circlePath = new Path(64);
		circlePath.Circle(3.25f, 3.5f, 2.5f);
		circleCanvas.FillPath(circlePath, new Paint(0xFFFFFFFF));
		AssertGolden("fractional circle", "00000000000000/0047DBF5A10900/10F2FFFFFF8300/3AFFFFFFFFB900/10F2FFFFFF8300/0047DBF5A10900/00000000000000", circle);
		Assert.Equal(new Rectangle(0, 1, 6, 5), circleCanvas.Damage);

		var integerCircle = new Surface(7, 7, 7);
		var integerCircleCanvas = new Canvas(integerCircle, 64);
		var integerCirclePath = new Path(64);
		integerCirclePath.Circle(3, 3, 2);
		integerCircleCanvas.FillPath(integerCirclePath, new Paint(0xFFFFFFFF));
		AssertGolden("integer circle", "00000000000000/004FE7E74F0000/00E7FFFFE70000/00E7FFFFE70000/004FE7E74F0000/00000000000000/00000000000000", integerCircle);
		Assert.Equal(new Rectangle(1, 1, 4, 4), integerCircleCanvas.Damage);

		var ellipse = new Surface(7, 7, 7);
		var ellipseCanvas = new Canvas(ellipse, 64);
		var ellipsePath = new Path(64);
		ellipsePath.Ellipse(3, 3, 2, 1);
		ellipseCanvas.FillPath(ellipsePath, new Paint(0xFFFFFFFF));
		AssertGolden("integer ellipse", "00000000000000/00000000000000/009BF3F39B0000/009BF3F39B0000/00000000000000/00000000000000/00000000000000", ellipse);
		Assert.Equal(new Rectangle(1, 2, 4, 2), ellipseCanvas.Damage);
	}

	[Fact]
	public void SelfIntersectingPathUsesRequestedFillRule()
	{
		var nonZero = new Surface(6, 6, 6);
		var evenOdd = new Surface(6, 6, 6);
		var path = new Path(32);
		path.MoveTo(0, 0);
		path.LineTo(6, 6);
		path.LineTo(0, 6);
		path.LineTo(6, 0);
		path.Close();
		var nonZeroCanvas = new Canvas(nonZero, 32);
		var evenOddCanvas = new Canvas(evenOdd, 32);

		nonZeroCanvas.FillPath(path, new Paint(0xFFFFFFFF), FillRule.NonZero);
		evenOddCanvas.FillPath(path, new Paint(0xFFFFFFFF), FillRule.EvenOdd);

		AssertGolden("self-intersecting nonzero", "80FFFFFFFF80/0080FFFF8000/000080800000/000080800000/0080FFFF8000/80FFFFFFFF80", nonZero);
		AssertGolden("self-intersecting even-odd", "80FFFFFFFF80/0080FFFF8000/000080800000/000080800000/0080FFFF8000/80FFFFFFFF80", evenOdd);
		Assert.Equal(new Rectangle(0, 0, 6, 6), nonZeroCanvas.Damage);
		Assert.Equal(new Rectangle(0, 0, 6, 6), evenOddCanvas.Damage);
	}

	[Theory]
	[InlineData(FillRule.NonZero)]
	[InlineData(FillRule.EvenOdd)]
	public void FractionalIntersectionAndInactiveContourPreserveCoverage(FillRule fillRule)
	{
		var surface = new Surface(2, 3, 5);
		var canvas = new Canvas(surface, 16);
		var path = new Path(16);
		path.MoveTo(0, 0.25f);
		path.LineTo(2, 1.25f);
		path.LineTo(0, 1.25f);
		path.LineTo(2, 0.25f);
		path.Close();
		path.Rect(0, 2, 2, 1);
		canvas.FillPath(path, new Paint(0xFFFFFFFF), fillRule);
		AssertGolden("fractional intersection and inactive contour", "5050/3030/FFFF", surface);
		Assert.Equal(new Rectangle(0, 0, 2, 3), canvas.Damage);
	}

	[Fact]
	public void FillRulesDistinguishNestedContours()
	{
		var nonZero = new Surface(6, 6, 6);
		var evenOdd = new Surface(6, 6, 6);
		var path = new Path(16);
		path.Rect(0, 0, 6, 6);
		path.Rect(2, 2, 2, 2);
		var nonZeroCanvas = new Canvas(nonZero, 16);
		var evenOddCanvas = new Canvas(evenOdd, 16);
		nonZeroCanvas.FillPath(path, new Paint(0xFFFFFFFF), FillRule.NonZero);
		evenOddCanvas.FillPath(path, new Paint(0xFFFFFFFF), FillRule.EvenOdd);
		Assert.Equal(0xFFFFFFFFu, nonZero.GetPixel(2, 2));
		Assert.Equal(0u, evenOdd.GetPixel(2, 2));
		Assert.Equal(new Rectangle(0, 0, 6, 6), nonZeroCanvas.Damage);
		Assert.Equal(new Rectangle(0, 0, 6, 6), evenOddCanvas.Damage);
	}

	[Fact]
	public void ClipCutsThroughCoverageAndTransformedShapeDamageIsBounded()
	{
		var clippedSurface = new Surface(4, 1, 4);
		var clippedCanvas = new Canvas(clippedSurface, 8);
		var rect = new Path(8);
		rect.Rect(0, 0, 4, 1);
		clippedCanvas.ClipRect(0.5f, 0, 2, 1);
		clippedCanvas.FillPath(rect, new Paint(0xFFFFFFFF));
		AssertGolden("fractional clip", "80FF8000", clippedSurface);
		Assert.Equal(new Rectangle(0, 0, 3, 1), clippedCanvas.Damage);

		var transformedSurface = new Surface(8, 6, 8);
		var transformedCanvas = new Canvas(transformedSurface, 8);
		var transformedPath = new Path(8);
		transformedPath.Rect(0.25f, 0.25f, 1, 1);
		transformedCanvas.Save();
		transformedCanvas.Translate(1, 1);
		transformedCanvas.Scale(2, 1);
		transformedCanvas.FillPath(transformedPath, new Paint(0xFFFFFFFF));
		Assert.Equal(new Rectangle(1, 1, 3, 2), transformedCanvas.Damage);
		transformedCanvas.Restore();
	}

	[Fact]
	public void DamageUnionsAndCanBeReset()
	{
		var surface = new Surface(12, 10, 12);
		var canvas = new Canvas(surface, 64);
		var path = new Path(64);
		path.Rect(1, 2, 2, 3);
		canvas.FillPath(path, new Paint(0xFFFFFFFF));
		path.Clear();
		path.Circle(8, 6, 2);
		canvas.FillPath(path, new Paint(0xFFFFFFFF));
		Assert.Equal(new Rectangle(1, 2, 9, 6), canvas.Damage);

		canvas.ResetDamage();
		Assert.False(canvas.HasDamage);
		Assert.Equal(new Rectangle(0, 0, 0, 0), canvas.Damage);
	}

	[Fact]
	public void RepeatedFillPathDoesNotAllocateAfterFirstUse()
	{
		var surface = new Surface(32, 24, 32);
		var canvas = new Canvas(surface, 64);
		var path = new Path(64);
		path.RoundedRect(2.25f, 3.5f, 20, 16, 4);
		var paint = new Paint(0xE0804020);
		for (var i = 0; i < 64; i++)
		{
			canvas.FillPath(path, paint);
			canvas.ResetDamage();
		}

		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 32; i++)
		{
			canvas.FillPath(path, paint);
			canvas.ResetDamage();
		}
		var after = System.GC.GetAllocatedBytesForCurrentThread();

		Assert.Equal(before, after);
	}

	[Fact]
	public void DivideRoundedPreservesOriginalArithmeticAtBoundaries()
	{
		var method = typeof(Canvas).GetMethod("DivideRounded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
		var values = new long[] { long.MinValue, long.MinValue + 1, -3, -2, -1, 0, 1, 2, 3, long.MaxValue };

		Assert.NotNull(method);

		foreach (var numerator in values)
		{
			foreach (var denominator in values)
			{
				if (denominator == 0)
					continue;

				var n = numerator;
				var d = denominator;

				unchecked
				{
					if (d < 0)
					{
						n = -n;
						d = -d;
					}

					var expected = (n + (n < 0 ? -d / 2 : d / 2)) / d;
					var actual = (long)method.Invoke(null, new object[] { numerator, denominator });

					Assert.Equal(expected, actual);
				}
			}
		}

		var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => method.Invoke(null, new object[] { 1L, 0L }));
		Assert.IsType<DivideByZeroException>(error.InnerException);
	}

	private static void AssertGolden(string shape, string expected, Surface surface)
	{
		var actual = new System.Text.StringBuilder();
		for (var y = 0; y < surface.Height; y++)
		{
			if (y != 0)
				actual.Append('/');
			for (var x = 0; x < surface.Width; x++)
			{
				var alpha = (int)(surface.GetPixel(x, y) >> 24);
				actual.Append("0123456789ABCDEF"[alpha >> 4]);
				actual.Append("0123456789ABCDEF"[alpha & 15]);
			}
		}
		Assert.True(expected == actual.ToString(), shape + " golden diverged. Expected: " + expected + "; actual: " + actual);
	}
}
