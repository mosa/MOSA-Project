// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal static class WallpaperPresentation
{
	internal static void FillStartup(Surface surface) =>
		Backgrounds.FillLinear(surface, 0xFF01052C, 0xFF00284E, true);

	internal static void Scale(Surface source, Surface destination)
	{
		if (source == null) throw new ArgumentNullException(nameof(source));
		if (destination == null) throw new ArgumentNullException(nameof(destination));
		if (source == destination) throw new ArgumentException("The destination must be a separate surface.", nameof(destination));
		for (var y = 0; y < destination.Height; y++)
		{
			var sourceY = (int)((long)y * source.Height / destination.Height);
			for (var x = 0; x < destination.Width; x++)
				destination.SetPixel(x, y, source.GetPixel((int)((long)x * source.Width / destination.Width), sourceY));
		}
	}
}
