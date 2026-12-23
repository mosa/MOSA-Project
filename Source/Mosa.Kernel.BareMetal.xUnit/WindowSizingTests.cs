// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowSizingTests
{
	[Theory]
	[InlineData(109, 60, ResizeEdges.Right)]
	[InlineData(50, 119, ResizeEdges.Bottom)]
	[InlineData(109, 119, ResizeEdges.Corner)]
	[InlineData(99, 109, ResizeEdges.Corner)]
	[InlineData(105, 105, ResizeEdges.None)]
	[InlineData(110, 60, ResizeEdges.None)]
	[InlineData(50, 120, ResizeEdges.None)]
	[InlineData(9, 60, ResizeEdges.None)]
	public void HitTestsRightBottomAndCorner(int x, int y, int expected)
	{
		var window = new Window("test", 10, 20, 100, 100);
		Assert.Equal((ResizeEdges)expected, WindowSizing.Hit(window, x, y));
	}
}
