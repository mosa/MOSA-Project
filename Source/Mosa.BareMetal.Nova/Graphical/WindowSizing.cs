// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal static class WindowSizing
{
	internal static bool Hit(Window client, int x, int y) =>
		x >= client.X + client.Client.Width - 12 && x < client.X + client.Client.Width
		&& y >= client.Y + client.Client.Height - 12 && y < client.Y + client.Client.Height;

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
