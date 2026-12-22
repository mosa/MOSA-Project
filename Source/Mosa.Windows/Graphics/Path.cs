// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>A retained fill path with fixed-point coordinates and caller-selected storage capacity.</summary>
public sealed class Path
{
	internal struct Segment
	{
		internal int X1;
		internal int Y1;
		internal int X2;
		internal int Y2;
	}

	private const int CurveSteps = 8;
	private const float Kappa = 0.55228475f;
	private readonly Segment[] segments;
	private int segmentCount;
	private int currentX;
	private int currentY;
	private int contourX;
	private int contourY;
	private bool hasCurrent;
	private bool contourOpen;

	public int Capacity => segments.Length;
	public int SegmentCount => segmentCount;

	public Path(int capacity)
	{
		if (capacity <= 0)
			throw new ArgumentOutOfRangeException(nameof(capacity));
		segments = new Segment[capacity];
	}

	public void Clear()
	{
		segmentCount = 0;
		hasCurrent = false;
		contourOpen = false;
	}

	public void MoveTo(float x, float y)
	{
		CloseOpenContour();
		currentX = contourX = ToFixed(x);
		currentY = contourY = ToFixed(y);
		hasCurrent = true;
		contourOpen = true;
	}

	public void LineTo(float x, float y)
	{
		EnsureCurrent();
		OpenContourIfNeeded();
		AddLine(ToFixed(x), ToFixed(y));
	}

	public void CubicTo(float control1X, float control1Y, float control2X, float control2Y, float x, float y)
	{
		EnsureCurrent();
		OpenContourIfNeeded();
		var x0 = currentX / 256f;
		var y0 = currentY / 256f;
		var x1 = control1X;
		var y1 = control1Y;
		var x2 = control2X;
		var y2 = control2Y;
		var x3 = x;
		var y3 = y;
		for (var step = 1; step <= CurveSteps; step++)
		{
			var t = step / (float)CurveSteps;
			var oneMinusT = 1f - t;
			var px = oneMinusT * oneMinusT * oneMinusT * x0
				+ 3f * oneMinusT * oneMinusT * t * x1
				+ 3f * oneMinusT * t * t * x2 + t * t * t * x3;
			var py = oneMinusT * oneMinusT * oneMinusT * y0
				+ 3f * oneMinusT * oneMinusT * t * y1
				+ 3f * oneMinusT * t * t * y2 + t * t * t * y3;
			AddLine(ToFixed(px), ToFixed(py));
		}
	}

	public void QuadTo(float controlX, float controlY, float x, float y)
	{
		EnsureCurrent();
		OpenContourIfNeeded();
		var x0 = currentX / 256f;
		var y0 = currentY / 256f;
		for (var step = 1; step <= CurveSteps; step++)
		{
			var t = step / (float)CurveSteps;
			var oneMinusT = 1f - t;
			var px = oneMinusT * oneMinusT * x0 + 2f * oneMinusT * t * controlX + t * t * x;
			var py = oneMinusT * oneMinusT * y0 + 2f * oneMinusT * t * controlY + t * t * y;
			AddLine(ToFixed(px), ToFixed(py));
		}
	}

	public void Close()
	{
		if (!hasCurrent || !contourOpen)
			return;
		AddSegment(currentX, currentY, contourX, contourY);
		currentX = contourX;
		currentY = contourY;
		contourOpen = false;
	}

	public void Rect(float x, float y, float width, float height)
	{
		ValidateDimensions(width, height);
		MoveTo(x, y);
		LineTo(x + width, y);
		LineTo(x + width, y + height);
		LineTo(x, y + height);
		Close();
	}

	public void RoundedRect(float x, float y, float width, float height, float radius)
	{
		ValidateDimensions(width, height);
		if (radius < 0f)
			throw new ArgumentOutOfRangeException(nameof(radius));
		var maximum = (width < height ? width : height) * 0.5f;
		if (radius > maximum)
			radius = maximum;
		if (radius == 0f)
		{
			Rect(x, y, width, height);
			return;
		}

		var k = radius * Kappa;
		MoveTo(x + radius, y);
		LineTo(x + width - radius, y);
		CubicTo(x + width - radius + k, y, x + width, y + radius - k, x + width, y + radius);
		LineTo(x + width, y + height - radius);
		CubicTo(x + width, y + height - radius + k, x + width - radius + k, y + height, x + width - radius, y + height);
		LineTo(x + radius, y + height);
		CubicTo(x + radius - k, y + height, x, y + height - radius + k, x, y + height - radius);
		LineTo(x, y + radius);
		CubicTo(x, y + radius - k, x + radius - k, y, x + radius, y);
		Close();
	}

	public void Ellipse(float centerX, float centerY, float radiusX, float radiusY)
	{
		if (radiusX < 0f || radiusY < 0f)
			throw new ArgumentOutOfRangeException();
		if (radiusX == 0f || radiusY == 0f)
			return;
		var x = centerX;
		var y = centerY;
		var rx = radiusX;
		var ry = radiusY;
		var kx = rx * Kappa;
		var ky = ry * Kappa;
		MoveTo(x + rx, y);
		CubicTo(x + rx, y + ky, x + kx, y + ry, x, y + ry);
		CubicTo(x - kx, y + ry, x - rx, y + ky, x - rx, y);
		CubicTo(x - rx, y - ky, x - kx, y - ry, x, y - ry);
		CubicTo(x + kx, y - ry, x + rx, y - ky, x + rx, y);
		Close();
	}

	public void Circle(float centerX, float centerY, float radius) => Ellipse(centerX, centerY, radius, radius);

	internal Segment GetSegment(int index) => segments[index];

	private void AddLine(int x, int y)
	{
		AddSegment(currentX, currentY, x, y);
		currentX = x;
		currentY = y;
	}

	private void AddSegment(int x1, int y1, int x2, int y2)
	{
		if (segmentCount == segments.Length)
			throw new InvalidOperationException("Path capacity exceeded.");
		segments[segmentCount++] = new Segment { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 };
	}

	private void CloseOpenContour()
	{
		if (hasCurrent && contourOpen)
			Close();
	}

	private void EnsureCurrent()
	{
		if (!hasCurrent)
			throw new InvalidOperationException("MoveTo must start a path contour.");
	}

	private void OpenContourIfNeeded()
	{
		if (contourOpen)
			return;
		contourX = currentX;
		contourY = currentY;
		contourOpen = true;
	}

	private static int ToFixed(float value)
	{
		if (float.IsNaN(value) || value < -262144f || value > 262143.996f)
			throw new ArgumentOutOfRangeException(nameof(value));
		return (int)(value * 256f + (value < 0f ? -0.5f : 0.5f));
	}

	private static void ValidateDimensions(float width, float height)
	{
		if (width < 0f || height < 0f || float.IsNaN(width) || float.IsNaN(height))
			throw new ArgumentOutOfRangeException();
	}
}
