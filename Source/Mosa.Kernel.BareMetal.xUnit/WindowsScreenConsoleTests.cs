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

	[Fact]
	public void BootCaptureReplaysBytesAndStopsAtHandoff()
	{
		var platform = new List<byte>();
		var captured = new RecordingOutput();
		var live = new RecordingOutput();
		Platform.ConsoleOutput = platform.Add;
		try
		{
			ScreenConsole.SetOutput(null);
			ScreenConsole.StartBootCapture(32);
			ScreenConsole.Write("boot ");
			ScreenConsole.Write('1');
			ScreenConsole.SetOutput(live);
			ScreenConsole.Write(" ok");
			ScreenConsole.ReplayBootCapture(captured);
			ScreenConsole.Write(" later");
			Assert.Equal("boot 1 ok", captured.Text.ToString());
			Assert.Equal(" ok later", live.Text.ToString());
			Assert.Equal("boot 1", System.Text.Encoding.ASCII.GetString(platform.ToArray()));
			ScreenConsole.ReplayBootCapture(captured);
			Assert.Equal("boot 1 ok", captured.Text.ToString());
		}
		finally
		{
			ScreenConsole.ReplayBootCapture(new RecordingOutput());
			ScreenConsole.SetOutput(null);
			Platform.ConsoleOutput = null;
		}
	}

	[Fact]
	public void BootCaptureCanSuppressPlatformOutputWithoutLosingCapturedOrLiveText()
	{
		var platform = new List<byte>();
		var captured = new RecordingOutput();
		var live = new RecordingOutput();
		Platform.ConsoleOutput = platform.Add;
		try
		{
			ScreenConsole.SetOutput(null);
			ScreenConsole.StartBootCapture(32, suppressPlatformOutput: true);
			ScreenConsole.Write("boot");
			Assert.Empty(platform);
			ScreenConsole.SetOutput(live);
			ScreenConsole.Write(" live");
			ScreenConsole.ReplayBootCapture(captured);
			Assert.Equal("boot live", captured.Text.ToString());
			Assert.Equal(" live", live.Text.ToString());
			ScreenConsole.SetOutput(null);
			ScreenConsole.Write('!');
			Assert.Equal(new byte[] { (byte)'!' }, platform);
		}
		finally
		{
			ScreenConsole.ReplayBootCapture(new RecordingOutput());
			ScreenConsole.SetOutput(null);
			Platform.ConsoleOutput = null;
		}
	}

	[Fact]
	public void BootCaptureReportsTruncation()
	{
		var captured = new RecordingOutput();
		try
		{
			ScreenConsole.SetOutput(null);
			ScreenConsole.StartBootCapture(3);
			ScreenConsole.Write("abcdef");
			ScreenConsole.ReplayBootCapture(captured);
			Assert.Equal("abc\n[Boot console capture truncated.]\n", captured.Text.ToString());
		}
		finally
		{
			ScreenConsole.ReplayBootCapture(new RecordingOutput());
			ScreenConsole.SetOutput(null);
		}
	}

	private sealed class RecordingOutput : IScreenConsoleOutput
	{
		public System.Text.StringBuilder Text { get; } = new();

		public void Write(byte value) => Text.Append((char)value);
		public void Write(string text) => Text.Append(text);
	}
}
