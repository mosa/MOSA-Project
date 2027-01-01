// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsConsoleBufferTests
{
	[Fact]
	public void WraparoundKeepsNewestRowsAndScrollback()
	{
		var buffer = new ConsoleBuffer(4, 2, 4, 1, 2);
		buffer.Write("a\nb\nc\nd\ne");
		Assert.Equal(4, buffer.RowCount);
		Assert.Equal('d', buffer.GetVisibleCell(0, 0).Character);
		Assert.Equal('e', buffer.GetVisibleCell(0, 1).Character);
		buffer.SetScrollback(2);
		Assert.Equal('b', buffer.GetVisibleCell(0, 0).Character);
		buffer.Write("\nf");
		Assert.Equal('c', buffer.GetVisibleCell(0, 0).Character);
		Assert.Equal(2, buffer.Scrollback);
	}

	[Fact]
	public void ControlsAndColorsUpdateCells()
	{
		var buffer = new ConsoleBuffer(8, 2, 4, 1, 2);
		buffer.Write("ab\bX\r\t");
		buffer.SetColors(3, 4);
		buffer.Write('z');
		Assert.Equal('z', buffer.GetVisibleCell(4, 0).Character);
		Assert.Equal(3u, buffer.GetVisibleCell(4, 0).Foreground);
		Assert.Equal(4u, buffer.GetVisibleCell(4, 0).Background);
	}

	[Fact]
	public void LargeBurstKeepsFinalVisibleState()
	{
		var buffer = new ConsoleBuffer(10, 2, 4, 1, 2);
		for (var i = 0; i < 100000; i++)
			buffer.Write("line\n");
		buffer.Write("end");
		Assert.Equal('l', buffer.GetVisibleCell(0, 0).Character);
		Assert.Equal('e', buffer.GetVisibleCell(0, 1).Character);
		Assert.Equal(4, buffer.RowCount);
	}

	[Fact]
	public void ParserHandlesFragmentedColorsAndRejectsUnsupportedSequences()
	{
		var buffer = new ConsoleBuffer(8, 2, 4, 0xFFFFFFFF, 0xFF000000);
		var parser = new ConsoleParser(buffer, 0xFFFFFFFF, 0xFF000000);
		Assert.True(parser.Write("\x1b[3"));
		Assert.True(parser.Write("1;44mR"));
		Assert.Equal(0xFFAA0000u, buffer.GetVisibleCell(0, 0).Foreground);
		Assert.Equal(0xFF0000AAu, buffer.GetVisibleCell(0, 0).Background);
		Assert.False(parser.Write("\x1b[1K"));
		Assert.True(parser.Write("\x1b[0mX"));
		Assert.Equal(0xFFFFFFFFu, buffer.GetVisibleCell(1, 0).Foreground);
	}

	[Fact]
	public void ScreenConsoleSequencesPositionAndClearWithoutErasingScrollback()
	{
		var buffer = new ConsoleBuffer(4, 2, 4, 1, 2);
		var parser = new ConsoleParser(buffer, 1, 2);
		Assert.True(parser.Write("a\nb\nc\x1b[1;"));
		Assert.True(parser.Write("2HX\nY"));
		Assert.Equal('b', buffer.GetVisibleCell(0, 0).Character);
		Assert.Equal('X', buffer.GetVisibleCell(1, 0).Character);
		Assert.Equal('Y', buffer.GetVisibleCell(0, 1).Character);
		Assert.Equal(3, buffer.RowCount);
		Assert.True(parser.Write("\x1b[2J\x1b[1;1HZ"));
		Assert.Equal('Z', buffer.GetVisibleCell(0, 0).Character);
		Assert.Equal(' ', buffer.GetVisibleCell(0, 1).Character);
		buffer.SetScrollback(1);
		Assert.Equal('a', buffer.GetVisibleCell(0, 0).Character);
	}

	[Fact]
	public void CursorPositionClampsAndFormfeedClearsTheViewport()
	{
		var buffer = new ConsoleBuffer(4, 2, 4, 1, 2);
		var parser = new ConsoleParser(buffer, 1, 2);
		Assert.True(parser.Write("\x1b[999;999HX"));
		Assert.Equal('X', buffer.GetVisibleCell(3, 1).Character);
		Assert.True(parser.Write("\fZ"));
		Assert.Equal('Z', buffer.GetVisibleCell(0, 0).Character);
		Assert.Equal(' ', buffer.GetVisibleCell(3, 1).Character);
	}

	[Fact]
	public void ResizeRetainsNewestRowsAndClipsColumns()
	{
		var buffer = new ConsoleBuffer(4, 2, 4, 1, 2);
		buffer.Write("abcd\nefgh\nijkl");
		var resized = buffer.Resize(2, 2, 2);
		Assert.Equal('e', resized.GetVisibleCell(0, 0).Character);
		Assert.Equal('f', resized.GetVisibleCell(1, 0).Character);
		Assert.Equal('i', resized.GetVisibleCell(0, 1).Character);
		Assert.Equal(2, resized.CursorColumn);
		Assert.Equal('e', buffer.GetVisibleCell(0, 0).Character);
	}
}
