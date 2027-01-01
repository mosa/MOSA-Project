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

	/// <summary>Flattens a cubic curve to the given tolerance in path-coordinate units.</summary>
	/// <remarks>Account for subsequent canvas scaling when choosing the tolerance.</remarks>
	public void CubicTo(float control1X, float control1Y, float control2X, float control2Y, float x, float y, float tolerance)
	{
		EnsureCurrent();
		if (float.IsNaN(tolerance) || tolerance < 1f / 256f || tolerance > 262143f)
			throw new ArgumentOutOfRangeException(nameof(tolerance));
		var x1 = ToFixed(control1X) / 256.0;
		var y1 = ToFixed(control1Y) / 256.0;
		var x2 = ToFixed(control2X) / 256.0;
		var y2 = ToFixed(control2Y) / 256.0;
		var x3 = ToFixed(x) / 256.0;
		var y3 = ToFixed(y) / 256.0;
		var x0 = currentX / 256.0;
		var y0 = currentY / 256.0;
		var remaining = segments.Length - segmentCount;
		FlattenCubic(x0, y0, x1, y1, x2, y2, x3, y3, tolerance * (double)tolerance, 0, false, ref remaining);
		OpenContourIfNeeded();
		FlattenCubic(x0, y0, x1, y1, x2, y2, x3, y3, tolerance * (double)tolerance, 0, true, ref remaining);
	}

	private void FlattenCubic(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3,
		double toleranceSquared, int depth, bool emit, ref int remaining)
	{
		if (DistanceSquared(x1, y1, x0, y0, x3, y3) <= toleranceSquared
			&& DistanceSquared(x2, y2, x0, y0, x3, y3) <= toleranceSquared)
		{
			if (emit)
				AddLine(ToFixed((float)x3), ToFixed((float)y3));
			else if (--remaining < 0)
				throw new InvalidOperationException("Path capacity exceeded.");
			return;
		}
		if (depth == 20)
			throw new InvalidOperationException("Curve subdivision limit exceeded.");
		var x01 = (x0 + x1) * 0.5;
		var y01 = (y0 + y1) * 0.5;
		var x12 = (x1 + x2) * 0.5;
		var y12 = (y1 + y2) * 0.5;
		var x23 = (x2 + x3) * 0.5;
		var y23 = (y2 + y3) * 0.5;
		var x012 = (x01 + x12) * 0.5;
		var y012 = (y01 + y12) * 0.5;
		var x123 = (x12 + x23) * 0.5;
		var y123 = (y12 + y23) * 0.5;
		var middleX = (x012 + x123) * 0.5;
		var middleY = (y012 + y123) * 0.5;
		FlattenCubic(x0, y0, x01, y01, x012, y012, middleX, middleY, toleranceSquared, depth + 1, emit, ref remaining);
		FlattenCubic(middleX, middleY, x123, y123, x23, y23, x3, y3, toleranceSquared, depth + 1, emit, ref remaining);
	}

	private static double DistanceSquared(double x, double y, double x0, double y0, double x1, double y1)
	{
		var dx = x1 - x0;
		var dy = y1 - y0;
		var length = dx * dx + dy * dy;
		var position = length == 0 ? 0 : ((x - x0) * dx + (y - y0) * dy) / length;
		if (position < 0) position = 0;
		if (position > 1) position = 1;
		dx = x - (x0 + position * dx);
		dy = y - (y0 + position * dy);
		return dx * dx + dy * dy;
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
