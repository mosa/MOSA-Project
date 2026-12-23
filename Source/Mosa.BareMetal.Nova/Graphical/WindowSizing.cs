// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

[Flags]
internal enum ResizeEdges
{
	None = 0,
	Right = 1,
	Bottom = 2,
	Corner = Right | Bottom
}

internal static class WindowSizing
{
	internal static ResizeEdges Hit(Window client, int x, int y)
	{
		var localX = x - client.X;
		var localY = y - client.Y;
		var width = client.Client.Width;
		var height = client.Client.Height;
		if (localX < 0 || localY < 0 || localX >= width || localY >= height)
			return ResizeEdges.None;
		if (localX >= width - 12 && localY >= height - 12)
			return ResizeEdges.Corner;
		if (localX >= width - 4)
			return ResizeEdges.Right;
		return localY >= height - 4 ? ResizeEdges.Bottom : ResizeEdges.None;
	}

	internal static int Width(Window client, int x, int desktopWidth, int minimum) =>
		Math.Clamp(x - client.X + 1, Math.Min(minimum, desktopWidth - client.X), desktopWidth - client.X);

	internal static int Height(Window client, int y, int workHeight, int minimum) =>
		Math.Clamp(y - client.Y + 1, Math.Min(minimum, workHeight - client.Y), workHeight - client.Y);

	internal static void Draw(Surface surface)
	{
		for (var row = 0; row < 3; row++)
			for (var column = 0; column <= row; column++)
				surface.Fill(surface.Width - 3 - column * 3, surface.Height - 3 - (row - column) * 3, 2, 2, 0xFF8290A0);
	}
}
