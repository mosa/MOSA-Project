// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Bounded desktop status history, retained even while its window is closed.</summary>
internal sealed class SystemConsoleLog
{
	internal ConsoleSession Session { get; } = new ConsoleSession(80, 24, 1024, 0xFFFFFFFF, 0xFF101820);

	internal string Write(ulong? tenths, string message)
	{
		if (message == null)
			throw new ArgumentNullException(nameof(message));
		var time = tenths.HasValue ? tenths.Value / 10 + "." + tenths.Value % 10 + "s" : "time unavailable";
		var line = "[" + time + "] " + message;
		if (!Session.Write(line + "\n"))
			throw new InvalidOperationException("System console status contains an unsupported control sequence.");
		return line;
	}

	internal static string WallpaperReadyMessage(ulong? tenths)
	{
		return "Wallpaper ready; creation time: " + (tenths.HasValue
			? tenths.Value / 10 + "." + tenths.Value % 10 + "s." : "unavailable.");
	}

	internal static string ResizeMessage(int oldWidth, int oldHeight, int width, int height)
	{
		return "Display resize: " + oldWidth + "x" + oldHeight + " -> " + width + "x" + height
			+ " (width " + Difference(oldWidth, width) + ", height " + Difference(oldHeight, height) + ")";
	}

	internal static string FormatIPv4(uint address)
	{
		return (address >> 24) + "." + ((address >> 16) & 255) + "." + ((address >> 8) & 255) + "." + (address & 255);
	}

	private static string Difference(int previous, int current)
	{
		var difference = (long)current - previous;
		return (difference < 0 ? "-" : "+") + (ulong)(difference < 0 ? -difference : difference);
	}
}
