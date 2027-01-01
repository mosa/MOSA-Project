// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;

namespace Mosa.Windows.Graphics;

/// <summary>Immediate-mode path filling over a premultiplied-ARGB surface.</summary>
public sealed class Canvas
{
	private const int FractionBits = 8;
	private const int FixedOne = 1 << FractionBits;
	private const int FullCoverage = FixedOne * FixedOne;

	private struct State
	{
		internal float ScaleX;
		internal float ScaleY;
		internal float TranslateX;
		internal float TranslateY;
		internal int ClipLeft;
		internal int ClipTop;
		internal int ClipRight;
		internal int ClipBottom;
		internal int ClipLeftFixed;
		internal int ClipTopFixed;
		internal int ClipRightFixed;
		internal int ClipBottomFixed;
	}

	private struct Edge
	{
		internal int X1;
		internal int Y1;
		internal int X2;
		internal int Y2;
		internal int MinY;
		internal int MaxY;
		internal int Winding;
	}

	private struct Crossing
	{
		internal int EdgeIndex;
		internal int X;
	}

	private readonly Surface surface;
	private readonly State[] states;
	private readonly int[] coverage;
	private readonly Crossing[] crossings;
	private readonly int[] activeEdges;
	private int stateIndex;
	private Edge[] edges;
	private int edgeCount;
	private int[] polygonX = new int[16];
	private int[] polygonY = new int[16];
	private int[] scratchX = new int[16];
	private int[] scratchY = new int[16];
	private int[] finalX;
	private int[] finalY;
	private int damageLeft;
	private int damageTop;
	private int damageRight;
	private int damageBottom;

	public Surface Surface => surface;
	public bool HasDamage { get; private set; }
	public Rectangle Damage => HasDamage
		? new Rectangle(damageLeft, damageTop, damageRight - damageLeft, damageBottom - damageTop)
		: new Rectangle(0, 0, 0, 0);

	public Canvas(Surface surface, int pathCapacity = 1024, int stateCapacity = 16)
	{
		this.surface = surface ?? throw new ArgumentNullException(nameof(surface));
		if (pathCapacity <= 0 || stateCapacity <= 0 || surface.Width > 262143 || surface.Height > 262143)
			throw new ArgumentOutOfRangeException();
		states = new State[stateCapacity];
		coverage = new int[surface.Width];
		crossings = new Crossing[pathCapacity];
		activeEdges = new int[pathCapacity];
		edges = new Edge[pathCapacity];
		states[0] = new State
		{
			ScaleX = 1f,
			ScaleY = 1f,
			ClipRight = surface.Width,
			ClipBottom = surface.Height,
			ClipRightFixed = surface.Width * FixedOne,
			ClipBottomFixed = surface.Height * FixedOne
		};
	}

	public void Save()
	{
		if (stateIndex + 1 == states.Length)
			throw new InvalidOperationException("Canvas state capacity exceeded.");
		states[stateIndex + 1] = states[stateIndex];
		stateIndex++;
	}

	public void Restore()
	{
		if (stateIndex == 0)
			throw new InvalidOperationException("Canvas state stack is empty.");
		stateIndex--;
	}

	public void Translate(float x, float y)
	{
		ValidateFinite(x);
		ValidateFinite(y);
		var translateX = states[stateIndex].TranslateX + x;
		var translateY = states[stateIndex].TranslateY + y;
		ValidateFinite(translateX);
		ValidateFinite(translateY);
		states[stateIndex].TranslateX = translateX;
		states[stateIndex].TranslateY = translateY;
	}

	public void Scale(float x, float y)
	{
		ValidateFinite(x);
		ValidateFinite(y);
		var scaleX = states[stateIndex].ScaleX * x;
		var scaleY = states[stateIndex].ScaleY * y;
		ValidateFinite(scaleX);
		ValidateFinite(scaleY);
		states[stateIndex].ScaleX = scaleX;
		states[stateIndex].ScaleY = scaleY;
	}

	public void ClipRect(float x, float y, float width, float height)
	{
		if (width < 0f || height < 0f)
			throw new ArgumentOutOfRangeException();
		var state = states[stateIndex];
		var x1 = x * state.ScaleX + state.TranslateX;
		var y1 = y * state.ScaleY + state.TranslateY;
		var x2 = (x + width) * state.ScaleX + state.TranslateX;
		var y2 = (y + height) * state.ScaleY + state.TranslateY;
		ValidateFinite(x1);
		ValidateFinite(y1);
		ValidateFinite(x2);
		ValidateFinite(y2);
		var leftFixed = ToFixed(Math.Min(x1, x2));
		var topFixed = ToFixed(Math.Min(y1, y2));
		var rightFixed = ToFixed(Math.Max(x1, x2));
		var bottomFixed = ToFixed(Math.Max(y1, y2));
		state.ClipLeftFixed = Math.Max(state.ClipLeftFixed, Math.Max(0, leftFixed));
		state.ClipTopFixed = Math.Max(state.ClipTopFixed, Math.Max(0, topFixed));
		state.ClipRightFixed = Math.Min(state.ClipRightFixed, Math.Min(surface.Width * FixedOne, rightFixed));
		state.ClipBottomFixed = Math.Min(state.ClipBottomFixed, Math.Min(surface.Height * FixedOne, bottomFixed));
		state.ClipLeft = FloorFixed(state.ClipLeftFixed);
		state.ClipTop = FloorFixed(state.ClipTopFixed);
		state.ClipRight = CeilFixed(state.ClipRightFixed);
		state.ClipBottom = CeilFixed(state.ClipBottomFixed);
		states[stateIndex] = state;
	}

	public void FillPath(Path path, Paint paint, FillRule fillRule = FillRule.NonZero)
	{
		FillPathCore(path, paint.Color, null, null, 0, 0, 0, 0, fillRule, false);
	}

	/// <summary>Fills a path with a gradient specified in surface coordinates.</summary>
	public void FillPath(Path path, LinearGradient gradient, int startX, int startY, int endX, int endY, FillRule fillRule = FillRule.NonZero, bool dither = false)
	{
		if (gradient == null)
			throw new ArgumentNullException(nameof(gradient));
		var dx = (double)endX - startX;
		var dy = (double)endY - startY;
		var lengthSquared = dx * dx + dy * dy;
		if (lengthSquared == 0)
			throw new ArgumentException("Gradient endpoints must differ.");
		var stepX = dx * 65536 / lengthSquared;
		var stepY = dy * 65536 / lengthSquared;
		FillPathCore(path, 0, gradient, null, startX, startY, stepX, stepY, fillRule, dither);
	}

	/// <summary>Fills a path with an elliptical gradient in surface coordinates.</summary>
	public void FillPath(Path path, RadialGradient gradient, int centerX, int centerY, int radiusX, int radiusY, FillRule fillRule = FillRule.NonZero)
	{
		if (gradient == null) throw new ArgumentNullException(nameof(gradient));
		if (radiusX <= 0 || radiusY <= 0) throw new ArgumentOutOfRangeException();
		FillPathCore(path, 0, null, gradient, centerX, centerY,
			1.0 / ((double)radiusX * radiusX), 1.0 / ((double)radiusY * radiusY), fillRule, false);
	}

	private void FillPathCore(Path path, uint color, LinearGradient gradient, RadialGradient radial, int startX, int startY, double stepX, double stepY, FillRule fillRule, bool dither)
	{
		if (path == null)
			throw new ArgumentNullException(nameof(path));
		if (fillRule != FillRule.NonZero && fillRule != FillRule.EvenOdd)
			throw new ArgumentOutOfRangeException(nameof(fillRule));
		if ((gradient == null && radial == null && (color >> 24) == 0) || path.SegmentCount == 0)
			return;
		var state = states[stateIndex];
		if (state.ClipRight <= state.ClipLeft || state.ClipBottom <= state.ClipTop)
			return;
		if (path.SegmentCount > edges.Length)
			throw new InvalidOperationException("Canvas path edge capacity exceeded.");

		BuildEdges(path, state);
		if (edgeCount == 0)
			return;
		var minY = int.MaxValue;
		var maxY = int.MinValue;
		for (var i = 0; i < edgeCount; i++)
		{
			if (edges[i].MinY < minY) minY = edges[i].MinY;
			if (edges[i].MaxY > maxY) maxY = edges[i].MaxY;
		}
		var firstRow = Math.Max(state.ClipTop, FloorFixed(minY));
		var lastRow = Math.Min(state.ClipBottom, CeilFixed(maxY));
		var damageMinX = surface.Width;
		var damageMinY = surface.Height;
		var damageMaxX = 0;
		var damageMaxY = 0;

		for (var row = firstRow; row < lastRow; row++)
		{
			var rowMinX = surface.Width;
			var rowMaxX = 0;
			var rowStart = row * FixedOne;
			var rowEnd = rowStart + FixedOne;
			var clippedRowStart = Math.Max(rowStart, state.ClipTopFixed);
			var clippedRowEnd = Math.Min(rowEnd, state.ClipBottomFixed);
			for (var x = state.ClipLeft; x < state.ClipRight; x++)
				coverage[x] = 0;

			var bandStart = clippedRowStart;
			while (bandStart < clippedRowEnd)
			{
				var bandEnd = FindNextBandEnd(bandStart, clippedRowEnd);
				if (bandEnd <= bandStart)
					break;
				RasterizeBand(bandStart, bandEnd, rowStart, state, fillRule);
				bandStart = bandEnd;
			}

			var xPosition = state.ClipLeft;
			var gradientPosition = ((double)xPosition - startX) * stepX + ((double)row - startY) * stepY;
			var radialY = (double)row - startY;
			var radialDistanceY = radialY * radialY * stepY;
			while (xPosition < state.ClipRight)
			{
				var amount = coverage[xPosition];
				if (gradient == null && radial == null && amount >= FullCoverage)
				{
					var start = xPosition++;
					while (xPosition < state.ClipRight && coverage[xPosition] >= FullCoverage)
						xPosition++;
					surface.BlendFill(start, row, xPosition - start, 1, color);
					if (start < rowMinX) rowMinX = start;
					if (xPosition > rowMaxX) rowMaxX = xPosition;
					continue;
				}
				if (amount > 0)
				{
					var alphaCoverage = (amount * 255 + FullCoverage / 2) / FullCoverage;
					if (alphaCoverage > 0)
					{
						var pixelColor = color;
						if (gradient != null)
						{
							var position = gradientPosition <= 0 ? 0
								: gradientPosition >= 65536 ? 65536 : (int)(gradientPosition + 0.5);
							pixelColor = dither ? gradient.SampleDithered(position, xPosition, row) : gradient.Sample(position);
						}
						else if (radial != null)
						{
							var radialX = (double)xPosition - startX;
							pixelColor = radial.SampleSquared(radialDistanceY + radialX * radialX * stepX);
						}
						if ((pixelColor >> 24) != 0)
						{
							surface.BlendPixelCoverage(xPosition, row, pixelColor, alphaCoverage);
							if (xPosition < rowMinX) rowMinX = xPosition;
							if (xPosition + 1 > rowMaxX) rowMaxX = xPosition + 1;
						}
					}
				}
				xPosition++;
				gradientPosition += stepX;
			}
			if (rowMaxX > rowMinX)
			{
				if (rowMinX < damageMinX) damageMinX = rowMinX;
				if (rowMaxX > damageMaxX) damageMaxX = rowMaxX;
				if (row < damageMinY) damageMinY = row;
				damageMaxY = row + 1;
			}
		}

		if (damageMaxX > damageMinX && damageMaxY > damageMinY)
			AddDamage(damageMinX, damageMinY, damageMaxX, damageMaxY);
	}

	public void ResetDamage()
	{
		HasDamage = false;
		damageLeft = damageTop = damageRight = damageBottom = 0;
	}

	private void BuildEdges(Path path, State state)
	{
		edgeCount = 0;
		for (var i = 0; i < path.SegmentCount; i++)
		{
			var segment = path.GetSegment(i);
			var x1 = ToFixed((segment.X1 / 256f) * state.ScaleX + state.TranslateX);
			var y1 = ToFixed((segment.Y1 / 256f) * state.ScaleY + state.TranslateY);
			var x2 = ToFixed((segment.X2 / 256f) * state.ScaleX + state.TranslateX);
			var y2 = ToFixed((segment.Y2 / 256f) * state.ScaleY + state.TranslateY);
			if (y1 == y2)
				continue;
			edges[edgeCount++] = new Edge
			{
				X1 = x1,
				Y1 = y1,
				X2 = x2,
				Y2 = y2,
				MinY = Math.Min(y1, y2),
				MaxY = Math.Max(y1, y2),
				Winding = y2 > y1 ? 1 : -1
			};
		}
	}

	private int FindNextBandEnd(int start, int rowEnd)
	{
		var next = rowEnd;
		var activeCount = 0;
		for (var i = 0; i < edgeCount; i++)
		{
			var edge = edges[i];
			if (edge.MinY > start && edge.MinY < next) next = edge.MinY;
			if (edge.MaxY > start && edge.MaxY < next) next = edge.MaxY;
			if (edge.MinY <= start && edge.MaxY > start)
				activeEdges[activeCount++] = i;
		}
		// No edge starts or ends inside this band, so only active edges can intersect.
		for (var i = 0; i < activeCount; i++)
			for (var j = i + 1; j < activeCount; j++)
			{
				var crossingY = FindEdgeIntersectionY(edges[activeEdges[i]], edges[activeEdges[j]], start, next);
				if (crossingY > start && crossingY < next)
					next = crossingY;
			}
		return next;
	}

	private static int FindEdgeIntersectionY(Edge first, Edge second, int start, int end)
	{
		var overlapTop = Math.Max(start, Math.Max(first.MinY, second.MinY));
		var overlapBottom = Math.Min(end, Math.Min(first.MaxY, second.MaxY));
		if (overlapBottom <= overlapTop)
			return -1;
		var firstDy = first.Y2 - first.Y1;
		var secondDy = second.Y2 - second.Y1;
		var firstDx = first.X2 - first.X1;
		var secondDx = second.X2 - second.X1;
		var denominator = (long)firstDx * secondDy - (long)secondDx * firstDy;
		if (denominator == 0)
			return -1;
		var firstC = (double)first.X1 * firstDy - (double)firstDx * first.Y1;
		var secondC = (double)second.X1 * secondDy - (double)secondDx * second.Y1;
		var intersectionY = (secondC * firstDy - firstC * secondDy) / denominator;
		if (intersectionY <= overlapTop || intersectionY >= overlapBottom)
			return -1;
		return (int)intersectionY;
	}

	private void RasterizeBand(int top, int bottom, int rowStart, State state, FillRule fillRule)
	{
		var middle = top + (bottom - top) / 2;
		var count = 0;
		for (var i = 0; i < edgeCount; i++)
		{
			var edge = edges[i];
			if (middle < edge.MinY || middle >= edge.MaxY)
				continue;
			var crossing = new Crossing { EdgeIndex = i, X = XAt(edge, middle) };
			var position = count;
			while (position > 0 && crossings[position - 1].X > crossing.X)
			{
				crossings[position] = crossings[position - 1];
				position--;
			}
			crossings[position] = crossing;
			count++;
		}
		var winding = 0;
		var parity = false;
		var startEdge = -1;
		var index = 0;
		while (index < count)
		{
			var groupStart = index;
			var x = crossings[index].X;
			var delta = 0;
			while (index < count && crossings[index].X == x)
			{
				delta += edges[crossings[index].EdgeIndex].Winding;
				index++;
			}
			var wasInside = fillRule == FillRule.EvenOdd ? parity : winding != 0;
			if (fillRule == FillRule.EvenOdd)
			{
				if (((index - groupStart) & 1) != 0)
					parity = !parity;
			}
			else
				winding += delta;
			var isInside = fillRule == FillRule.EvenOdd ? parity : winding != 0;
			if (!wasInside && isInside)
				startEdge = crossings[groupStart].EdgeIndex;
			else if (wasInside && !isInside && startEdge >= 0)
			{
				AddInterval(edges[startEdge], edges[crossings[groupStart].EdgeIndex], top, bottom, rowStart, state);
				startEdge = -1;
			}
		}
	}

	private void AddInterval(Edge left, Edge right, int top, int bottom, int rowStart, State state)
	{
		var leftTop = XAt(left, top);
		var rightTop = XAt(right, top);
		var leftBottom = XAt(left, bottom);
		var rightBottom = XAt(right, bottom);
		if (rightTop < leftTop) rightTop = leftTop;
		if (rightBottom < leftBottom) rightBottom = leftBottom;
		var minX = Math.Max(state.ClipLeft, FloorFixed(Math.Min(leftTop, leftBottom)));
		var maxX = Math.Min(state.ClipRight, CeilFixed(Math.Max(rightTop, rightBottom)));
		if (maxX <= minX)
			return;
		for (var x = minX; x < maxX; x++)
		{
			var pixelLeft = x * FixedOne;
			var pixelRight = pixelLeft + FixedOne;
			if (pixelLeft >= Math.Max(leftTop, leftBottom) && pixelRight <= Math.Min(rightTop, rightBottom)
				&& pixelLeft >= state.ClipLeftFixed && pixelRight <= state.ClipRightFixed)
			{
				AddCoverage(x, (bottom - top) * FixedOne);
				continue;
			}
			var count = 4;
			polygonX[0] = leftTop;
			polygonY[0] = top;
			polygonX[1] = rightTop;
			polygonY[1] = top;
			polygonX[2] = rightBottom;
			polygonY[2] = bottom;
			polygonX[3] = leftBottom;
			polygonY[3] = bottom;
			Clip(true, Math.Max(pixelLeft, state.ClipLeftFixed), true, ref count);
			Clip(true, Math.Min(pixelRight, state.ClipRightFixed), false, ref count);
			Clip(false, Math.Max(rowStart, state.ClipTopFixed), true, ref count);
			Clip(false, Math.Min(rowStart + FixedOne, state.ClipBottomFixed), false, ref count);
			if (count < 3)
				continue;
			long twiceArea = 0;
			for (var point = 0; point < count; point++)
			{
				var nextPoint = point + 1 == count ? 0 : point + 1;
				twiceArea += (long)finalX[point] * finalY[nextPoint] - (long)finalY[point] * finalX[nextPoint];
			}
			var area = (int)((twiceArea < 0 ? -twiceArea : twiceArea) / 2);
			if (area > 0)
				AddCoverage(x, area);
		}
	}

	private void Clip(bool vertical, int bound, bool keepGreater, ref int count)
	{
		var sourceX = polygonX;
		var sourceY = polygonY;
		var destinationX = scratchX;
		var destinationY = scratchY;
		var outputCount = 0;
		for (var i = 0; i < count; i++)
		{
			var next = i + 1 == count ? 0 : i + 1;
			var ax = sourceX[i];
			var ay = sourceY[i];
			var bx = sourceX[next];
			var by = sourceY[next];
			var av = vertical ? ax : ay;
			var bv = vertical ? bx : by;
			var aInside = keepGreater ? av >= bound : av <= bound;
			var bInside = keepGreater ? bv >= bound : bv <= bound;
			if (aInside != bInside)
			{
				var denominator = (long)bv - av;
				var offset = (long)bound - av;
				var other = vertical
					? ay + DivideRounded(((long)by - ay) * offset, denominator)
					: ax + DivideRounded(((long)bx - ax) * offset, denominator);
				destinationX[outputCount] = vertical ? bound : (int)other;
				destinationY[outputCount] = vertical ? (int)other : bound;
				outputCount++;
			}
			if (bInside)
			{
				destinationX[outputCount] = bx;
				destinationY[outputCount] = by;
				outputCount++;
			}
		}
		var tempX = polygonX;
		var tempY = polygonY;
		polygonX = scratchX;
		polygonY = scratchY;
		scratchX = tempX;
		scratchY = tempY;
		finalX = polygonX;
		finalY = polygonY;
		count = outputCount;
	}

	private void AddCoverage(int x, int amount)
	{
		var value = coverage[x] + amount;
		coverage[x] = value > FullCoverage ? FullCoverage : value;
	}

	private void AddDamage(int left, int top, int right, int bottom)
	{
		if (!HasDamage)
		{
			damageLeft = left;
			damageTop = top;
			damageRight = right;
			damageBottom = bottom;
			HasDamage = true;
			return;
		}
		damageLeft = Math.Min(damageLeft, left);
		damageTop = Math.Min(damageTop, top);
		damageRight = Math.Max(damageRight, right);
		damageBottom = Math.Max(damageBottom, bottom);
	}

	private static int XAt(Edge edge, int y)
	{
		return edge.X1 + (int)(((long)(edge.X2 - edge.X1) * (y - edge.Y1)) / (edge.Y2 - edge.Y1));
	}

	private static long DivideRounded(long numerator, long denominator)
	{
		if (denominator < 0)
		{
			numerator = -numerator;
			denominator = -denominator;
		}

		var rounding = (numerator < 0 ? -denominator : denominator) / 2;

		return (numerator + rounding) / denominator;
	}

	private static int ToFixed(float value)
	{
		ValidateFinite(value);
		if (value < -262144f || value > 262143.996f)
			throw new ArgumentOutOfRangeException(nameof(value));
		return (int)(value * FixedOne + (value < 0f ? -0.5f : 0.5f));
	}

	private static int FloorFixed(int value) => value >= 0 ? value / FixedOne : -((-value + FixedOne - 1) / FixedOne);
	private static int CeilFixed(int value) => value >= 0 ? (value + FixedOne - 1) / FixedOne : -(-value / FixedOne);
	private static int Floor(float value) { var integer = (int)value; return value < integer ? integer - 1 : integer; }
	private static int Ceil(float value) { var integer = (int)value; return value > integer ? integer + 1 : integer; }

	private static void ValidateFinite(float value)
	{
		if (float.IsNaN(value) || value < -262144f || value > 262143.996f)
			throw new ArgumentOutOfRangeException(nameof(value));
	}
}
