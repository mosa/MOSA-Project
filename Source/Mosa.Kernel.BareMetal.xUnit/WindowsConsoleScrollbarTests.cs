// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsConsoleScrollbarTests
{
	[Fact]
	public void PagesAndDragsThroughBoundedHistoryThenClears()
	{
		var session = new ConsoleSession(10, 4, 16, 0xFFFFFFFF, 0xFF101820);
		var snapshot = new ConsoleSnapshot(10, 4);
		var surface = new Surface(96, 64, 96);
		var bar = new ConsoleScrollbar();
		for (var i = 0; i < 30; i++) session.Write(i + "\n");
		session.Capture(snapshot);
		Assert.Equal(12, snapshot.MaxScrollback);
		Assert.Equal(48, bar.Thumb(snapshot, surface).Y);
		Assert.False(bar.MouseDown(session, snapshot, surface, 79, 0));
		Assert.True(bar.MouseDown(session, snapshot, surface, 84, 0));
		session.Capture(snapshot);
		Assert.Equal(3, snapshot.Scrollback);
		var thumb = bar.Thumb(snapshot, surface);
		bar.MouseDown(session, snapshot, surface, 84, thumb.Y + 2);
		bar.MouseMove(session, snapshot, surface, 2, true);
		session.Capture(snapshot);
		Assert.Equal(12, snapshot.Scrollback);
		Assert.Equal('1', snapshot.GetVisibleCell(0, 0).Character);
		Assert.Equal('5', snapshot.GetVisibleCell(1, 0).Character);
		bar.MouseMove(session, snapshot, surface, 100, true);
		session.Capture(snapshot);
		Assert.Equal(0, snapshot.Scrollback);
		bar.MouseMove(session, snapshot, surface, 0, false);
		bar.MouseMove(session, snapshot, surface, 0, true);
		session.Capture(snapshot);
		Assert.Equal(0, snapshot.Scrollback);
		session.Clear();
		session.Capture(snapshot);
		Assert.Equal(0, snapshot.MaxScrollback);
		Assert.Equal(64, bar.Thumb(snapshot, surface).Height);
		bar.Draw(snapshot, surface);
		Assert.Equal(0xFF34445Au, surface.GetPixel(84, 32));
	}

	[Fact]
	public void ResizePreservesHistoryAndScrollPosition()
	{
		var session = new ConsoleSession(10, 4, 16, 0xFFFFFFFF, 0xFF101820);
		for (var i = 0; i < 10; i++) session.Write(i + "\n");
		session.SetScrollback(3);
		session.Resize(12, 5, 16);
		var snapshot = new ConsoleSnapshot(12, 5);
		session.Capture(snapshot);
		Assert.Equal(6, snapshot.MaxScrollback);
		Assert.Equal(3, snapshot.Scrollback);
		Assert.Equal('3', snapshot.GetVisibleCell(0, 0).Character);
	}
}
