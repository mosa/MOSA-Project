// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows.Graphics;

/// <summary>Bounded, softly fading elliptical overlays for lighting and highlights.</summary>
public static class Lighting
{
	/// <summary>Composites a premultiplied color with a smooth radial falloff.</summary>
	/// <param name="additive">Use clamped additive compositing instead of source-over.</param>
	public static void Radial(Surface surface, int centerX, int centerY, int radiusX, int radiusY, uint color, bool additive = false)
	{
		if (surface == null) throw new ArgumentNullException(nameof(surface));
		if (radiusX <= 0 || radiusY <= 0) throw new ArgumentOutOfRangeException();
		_ = new Paint(color);
		var left = Math.Max(0L, (long)centerX - radiusX);
		var right = Math.Min((long)surface.Width, (long)centerX + radiusX + 1);
		var top = Math.Max(0L, (long)centerY - radiusY);
		var bottom = Math.Min((long)surface.Height, (long)centerY + radiusY + 1);
		if (left >= right || top >= bottom) return;
		var xFactor = 1.0 / ((double)radiusX * radiusX);
		var yFactor = 1.0 / ((double)radiusY * radiusY);
		for (var y = (int)top; y < bottom; y++)
		{
			var dy = (double)y - centerY;
			var yDistance = dy * dy * yFactor;
			for (var x = (int)left; x < right; x++)
			{
				var dx = (double)x - centerX;
				var remaining = 1.0 - yDistance - dx * dx * xFactor;
				if (remaining <= 0) continue;
				var coverage = (int)(remaining * remaining * 255 + 0.5);
				if (additive)
					surface.SetPixel(x, y, Color32.Add(surface.GetPixel(x, y), Color32.Opacity(color, (byte)coverage)));
				else
					surface.BlendPixelCoverage(x, y, color, coverage);
			}
		}
	}

	/// <summary>Blurs a source alpha mask and composites it as a colored shadow.</summary>
	/// <remarks>The source rectangle must be in bounds. Temporary surfaces are limited to that
	/// rectangle plus the blur's support; the destination may be clipped and may also be the mask.</remarks>
	public static void DropShadow(Surface destination, Surface mask, int sourceX, int sourceY, int width, int height,
		int destinationX, int destinationY, uint color, int radius, int passes = 3)
	{
		BlurMask(destination, mask, sourceX, sourceY, width, height, destinationX, destinationY, color, radius, passes, false);
	}

	/// <summary>Composites a soft glow outside a selected alpha mask.</summary>
	/// <remarks>The mask may be the destination. Temporary storage is limited to the selected rectangle and blur support.</remarks>
	public static void EdgeGlow(Surface destination, Surface mask, int sourceX, int sourceY, int width, int height,
		int destinationX, int destinationY, uint color, int radius, int passes = 3)
	{
		BlurMask(destination, mask, sourceX, sourceY, width, height, destinationX, destinationY, color, radius, passes, true);
	}

	private static void BlurMask(Surface destination, Surface mask, int sourceX, int sourceY, int width, int height,
		int destinationX, int destinationY, uint color, int radius, int passes, bool outerOnly)
	{
		if (destination == null) throw new ArgumentNullException(nameof(destination));
		if (mask == null) throw new ArgumentNullException(nameof(mask));
		if (sourceX < 0 || sourceY < 0 || width <= 0 || height <= 0
			|| (long)sourceX + width > mask.Width || (long)sourceY + height > mask.Height)
			throw new ArgumentOutOfRangeException();
		if (radius < 0 || radius > 1024) throw new ArgumentOutOfRangeException(nameof(radius));
		if (passes < 1 || passes > 16) throw new ArgumentOutOfRangeException(nameof(passes));
		_ = new Paint(color);
		var padding = radius * passes;
		var shadowWidth = (long)width + padding * 2L;
		var shadowHeight = (long)height + padding * 2L;
		if (shadowWidth > int.MaxValue || shadowHeight > int.MaxValue || shadowWidth * shadowHeight > int.MaxValue)
			throw new ArgumentOutOfRangeException();
		var left = (long)destinationX - padding;
		var top = (long)destinationY - padding;
		var clipLeft = Math.Max(0L, left);
		var clipTop = Math.Max(0L, top);
		var clipRight = Math.Min((long)destination.Width, left + shadowWidth);
		var clipBottom = Math.Min((long)destination.Height, top + shadowHeight);
		if (clipLeft >= clipRight || clipTop >= clipBottom) return;
		var shadow = new Surface((int)shadowWidth, (int)shadowHeight, (int)shadowWidth);
		for (var y = 0; y < height; y++)
			for (var x = 0; x < width; x++)
				shadow.SetPixel(x + padding, y + padding, Color32.Opacity(color, (byte)(mask.GetPixel(sourceX + x, sourceY + y) >> 24)));
		Blur.Box(shadow, 0, 0, shadow.Width, shadow.Height, radius, passes);
		if (outerOnly)
			for (var y = 0; y < height; y++)
				for (var x = 0; x < width; x++)
				{
					var inverse = (byte)(255 - (mask.GetPixel(sourceX + x, sourceY + y) >> 24));
					shadow.SetPixel(x + padding, y + padding, Color32.Opacity(shadow.GetPixel(x + padding, y + padding), inverse));
				}
		destination.Blit(shadow, (int)(clipLeft - left), (int)(clipTop - top), (int)clipLeft, (int)clipTop,
			(int)(clipRight - clipLeft), (int)(clipBottom - clipTop));
	}
}
