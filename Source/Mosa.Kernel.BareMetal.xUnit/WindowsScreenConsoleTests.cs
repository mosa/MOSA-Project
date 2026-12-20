// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsScreenConsoleTests
{
	[Fact]
	public void OutputHandoffPreservesPlatformAndRoutesControlSequences()
	{
		var platform = new List<byte>();
		Platform.ConsoleOutput = platform.Add;
		var session = new ConsoleSession(8, 2, 4, 0xFFFFFFFF, 0xFF101820);
		var snapshot = new ConsoleSnapshot(8, 2);
		try
		{
			ScreenConsole.SetOutput(null);
			ScreenConsole.Write("boot");
			ScreenConsole.SetOutput(new WindowsConsoleOutput(session));
			ScreenConsole.SetForground(ScreenColor.BrightGreen);
			ScreenConsole.Write("hello");
			ScreenConsole.Write("\u0141");
			ScreenConsole.Goto(1, 0);
			ScreenConsole.Write("x");
			session.Capture(snapshot);
			Assert.Equal(new byte[] { (byte)'b', (byte)'o', (byte)'o', (byte)'t' }, platform);
			Assert.Equal('h', snapshot.GetVisibleCell(0, 0).Character);
			Assert.Equal(0xFF55FF55u, snapshot.GetVisibleCell(0, 0).Foreground);
			Assert.Equal('A', snapshot.GetVisibleCell(5, 0).Character);
			Assert.Equal('x', snapshot.GetVisibleCell(0, 1).Character);
			ScreenConsole.ClearScreen();
			session.Capture(snapshot);
			Assert.Equal(' ', snapshot.GetVisibleCell(0, 0).Character);
			Assert.Equal(0, snapshot.CursorColumn);
			Assert.Equal(0, snapshot.CursorRow);
			ScreenConsole.SetOutput(null);
			ScreenConsole.Write('!');
			Assert.Equal((byte)'!', platform[4]);
		}
		finally
		{
			ScreenConsole.SetOutput(null);
			Platform.ConsoleOutput = null;
		}
	}
}
