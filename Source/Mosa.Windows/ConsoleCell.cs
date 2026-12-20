// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Windows;

public readonly struct ConsoleCell
{
	public char Character { get; }
	public uint Foreground { get; }
	public uint Background { get; }

	public ConsoleCell(char character, uint foreground, uint background)
	{
		Character = character;
		Foreground = foreground;
		Background = background;
	}
}
