// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.BareMetal.Nova.Console;

/// <summary>Diagnostic output directed either to the console or a caller-owned terminal.</summary>
public sealed class ReportOutput
{
	private readonly Action<string> write;
	private ConsoleColor foreground = ConsoleColor.White;

	public ReportOutput(Action<string> write = null)
	{
		this.write = write;
	}

	public ConsoleColor ForegroundColor
	{
		get => write == null ? System.Console.ForegroundColor : foreground;
		set
		{
			if (write == null)
				System.Console.ForegroundColor = value;
			else
			{
				foreground = value;
				var code = value switch
				{
					ConsoleColor.Black => 30,
					ConsoleColor.Blue => 34,
					ConsoleColor.Green => 32,
					ConsoleColor.Cyan => 36,
					ConsoleColor.Red => 31,
					ConsoleColor.Magenta => 35,
					ConsoleColor.Brown => 35,
					ConsoleColor.Gray => 97,
					ConsoleColor.Yellow => 33,
					ConsoleColor.DarkGray => 90,
					ConsoleColor.LightBlue => 94,
					ConsoleColor.LightGreen => 92,
					ConsoleColor.LightCyan => 96,
					ConsoleColor.LightRed => 91,
					ConsoleColor.LightMagenta => 95,
					ConsoleColor.White => 37,
					_ => throw new ArgumentOutOfRangeException(nameof(value))
				};
				Write("\x1b[" + code + "m");
			}
		}
	}

	public void Write(string text)
	{
		if (write == null)
			System.Console.Write(text);
		else
			write(text);
	}

	public void Write(char character) => Write(character.ToString());
	public void WriteLine(string text) => Write(text + "\n");
	public void WriteLine() => Write("\n");

	public void Bullet(ConsoleColor color)
	{
		var restore = ForegroundColor;
		ForegroundColor = color;
		Write("*");
		ForegroundColor = restore;
	}

	public void InBrackets(string message, ConsoleColor outerColor, ConsoleColor innerColor)
	{
		var restore = ForegroundColor;
		ForegroundColor = outerColor;
		Write("[");
		ForegroundColor = innerColor;
		Write(message);
		ForegroundColor = outerColor;
		Write("]");
		ForegroundColor = restore;
	}
}
