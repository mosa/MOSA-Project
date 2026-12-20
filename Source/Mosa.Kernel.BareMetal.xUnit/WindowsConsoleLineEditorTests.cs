// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsConsoleLineEditorTests
{
	[Fact]
	public void EditsBoundedLinesAndResetsAfterTake()
	{
		var editor = new ConsoleLineEditor(2);
		Assert.False(editor.Accept('\b', out var echo));
		Assert.Equal("", echo);
		Assert.False(editor.Accept('a', out echo));
		Assert.Equal("a", echo);
		Assert.False(editor.Accept('b', out echo));
		Assert.Equal("b", echo);
		Assert.False(editor.Accept('c', out echo));
		Assert.Equal("", echo);
		Assert.False(editor.Accept('\b', out echo));
		Assert.Equal("\b \b", echo);
		Assert.False(editor.Accept('d', out echo));
		Assert.True(editor.Accept('\n', out echo));
		Assert.Equal("\n", echo);
		Assert.Equal("ad", editor.TakeLine());
		Assert.True(editor.Accept('\n', out echo));
		Assert.Equal("", editor.TakeLine());
	}

	[Fact]
	public void RejectsInvalidCapacityAndIgnoresOtherControlCharacters()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new ConsoleLineEditor(0));
		var editor = new ConsoleLineEditor(1);
		Assert.False(editor.Accept('\t', out var echo));
		Assert.Equal("", echo);
		Assert.Equal("", editor.TakeLine());
	}
}
