// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Routes the existing screen-console byte stream to a graphical console session.</summary>
internal sealed class WindowsConsoleOutput : IScreenConsoleOutput
{
	private readonly ConsoleSession session;

	public WindowsConsoleOutput(ConsoleSession session)
	{
		this.session = session ?? throw new ArgumentNullException(nameof(session));
	}

	public void Write(byte value)
	{
		if (!session.Write((char)value))
			Mosa.Kernel.BareMetal.Debug.WriteLineM1("W", "nova", "screen_console.control_sequence.unsupported");
	}

	public void Write(string text)
	{
		if (!session.WriteBytes(text))
			Mosa.Kernel.BareMetal.Debug.WriteLineM1("W", "nova", "screen_console.control_sequence.unsupported");
	}
}
