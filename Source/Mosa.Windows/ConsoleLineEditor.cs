// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Bounded line editing for keyboard input delivered by a desktop event loop.</summary>
public sealed class ConsoleLineEditor
{
	private readonly char[] characters;
	private int length;

	public ConsoleLineEditor(int capacity)
	{
		if (capacity <= 0)
			throw new ArgumentOutOfRangeException(nameof(capacity));
		characters = new char[capacity];
	}

	/// <summary>Applies a character and returns the text to echo; enter completes the line.</summary>
	public bool Accept(char character, out string echo)
	{
		echo = string.Empty;
		if (character == '\n')
		{
			echo = "\n";
			return true;
		}
		if (character == '\b')
		{
			if (length != 0)
			{
				length--;
				echo = "\b \b";
			}
		}
		else if (character >= ' ' && length < characters.Length)
		{
			characters[length++] = character;
			echo = character.ToString();
		}
		return false;
	}

	public string TakeLine()
	{
		var result = new string(characters, 0, length);
		length = 0;
		return result;
	}
}
