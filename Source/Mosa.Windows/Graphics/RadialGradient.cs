// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>Multi-stop elliptical radial gradient with premultiplied colors.</summary>
public sealed class RadialGradient
{
	private readonly LinearGradient colors;

	public RadialGradient(GradientStop[] stops)
	{
		colors = new LinearGradient(stops);
	}

	internal uint SampleSquared(double squared) => colors.Sample(squared >= 1 ? 65536 : (int)(Math.Sqrt(squared) * 65536 + 0.5));

	/// <summary>Composites a radial gradient over a clipped rectangle of a surface.</summary>
	/// <remarks>The final stop extends beyond the ellipse. Radii are measured in surface pixels.</remarks>
	public void Fill(Surface surface, int x, int y, int width, int height, int centerX, int centerY, int radiusX, int radiusY)
	{
		if (surface == null) throw new ArgumentNullException(nameof(surface));
		if (radiusX <= 0 || radiusY <= 0) throw new ArgumentOutOfRangeException();
		if (width <= 0 || height <= 0) return;
		var left = Math.Max(0L, x);
		var top = Math.Max(0L, y);
		var right = Math.Min((long)surface.Width, (long)x + width);
		var bottom = Math.Min((long)surface.Height, (long)y + height);
		if (right <= left || bottom <= top) return;
		var horizontalFactor = 1.0 / ((double)radiusX * radiusX);
		var verticalFactor = 1.0 / ((double)radiusY * radiusY);
		for (var row = (int)top; row < bottom; row++)
		{
			var dy = (double)row - centerY;
			var verticalDistance = dy * dy * verticalFactor;
			for (var column = (int)left; column < right; column++)
			{
				var dx = (double)column - centerX;
				var squared = verticalDistance + dx * dx * horizontalFactor;
				surface.BlendFill(column, row, 1, 1, SampleSquared(squared));
			}
		}
	}
}
