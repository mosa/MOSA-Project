// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Processes text, cursor positioning, screen clearing and ANSI SGR colors.</summary>
public sealed class ConsoleParser
{
	private static readonly uint[] Colors =
	{
		0xFF000000, 0xFFAA0000, 0xFF00AA00, 0xFFAA5500,
		0xFF0000AA, 0xFFAA00AA, 0xFF00AAAA, 0xFFAAAAAA,
		0xFF555555, 0xFFFF5555, 0xFF55FF55, 0xFFFFFF55,
		0xFF5555FF, 0xFFFF55FF, 0xFF55FFFF, 0xFFFFFFFF
	};

	private ConsoleBuffer buffer;
	private readonly uint defaultForeground;
	private readonly uint defaultBackground;
	private readonly int[] parameters = new int[8];
	private uint foreground;
	private uint background;
	private int state;
	private int count;

	public ConsoleParser(ConsoleBuffer buffer, uint foreground, uint background)
	{
		this.buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
		defaultForeground = this.foreground = foreground;
		defaultBackground = this.background = background;
		buffer.SetColors(foreground, background);
	}

	public bool Write(char character)
	{
		if (state == 0)
		{
			if (character == '\x1b')
				state = 1;
			else
				buffer.Write(character);
			return true;
		}
		if (state == 1)
		{
			if (character != '[')
				return ResetAndFail();
			state = 2;
			count = 1;
			parameters[0] = 0;
			return true;
		}
		if (character >= '0' && character <= '9')
		{
			var value = parameters[count - 1];
			if (value > 999)
				return ResetAndFail();
			parameters[count - 1] = value * 10 + character - '0';
			return true;
		}
		if (character == ';')
		{
			if (count == parameters.Length)
				return ResetAndFail();
			parameters[count++] = 0;
			return true;
		}
		if (character == 'H' || character == 'f')
		{
			if (count > 2)
				return ResetAndFail();
			var row = parameters[0] == 0 ? 0 : parameters[0] - 1;
			var column = count < 2 || parameters[1] == 0 ? 0 : parameters[1] - 1;
			buffer.SetCursorPosition(Math.Min(column, buffer.Columns - 1), Math.Min(row, buffer.VisibleRows - 1));
			state = 0;
			return true;
		}
		if (character == 'J')
		{
			if (count != 1 || parameters[0] != 2)
				return ResetAndFail();
			buffer.ClearVisible();
			state = 0;
			return true;
		}
		if (character != 'm')
			return ResetAndFail();
		for (var i = 0; i < count; i++)
		{
			var value = parameters[i];
			if (value != 0 && value != 39 && value != 49 && (value < 30 || value > 37)
				&& (value < 40 || value > 47) && (value < 90 || value > 97) && (value < 100 || value > 107))
				return ResetAndFail();
		}
		for (var i = 0; i < count; i++)
		{
			var value = parameters[i];
			if (value == 0)
			{
				foreground = defaultForeground;
				background = defaultBackground;
			}
			else if (value == 39)
				foreground = defaultForeground;
			else if (value == 49)
				background = defaultBackground;
			else if (value >= 100)
				background = Colors[value - 100 + 8];
			else if (value >= 90)
				foreground = Colors[value - 90 + 8];
			else if (value >= 40)
				background = Colors[value - 40];
			else
				foreground = Colors[value - 30];
		}
		buffer.SetColors(foreground, background);
		state = 0;
		return true;
	}

	public bool Write(string text)
	{
		if (text == null)
			throw new ArgumentNullException(nameof(text));
		for (var i = 0; i < text.Length; i++)
			if (!Write(text[i]))
				return false;
		return true;
	}

	internal void SetBuffer(ConsoleBuffer replacement)
	{
		buffer = replacement ?? throw new ArgumentNullException(nameof(replacement));
	}

	private bool ResetAndFail()
	{
		state = 0;
		return false;
	}
}
