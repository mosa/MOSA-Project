// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class DesktopStartupLayoutTests
{
	[Theory]
	[InlineData(320, 240)]
	[InlineData(640, 480)]
	[InlineData(1280, 720)]
	[InlineData(1920, 1080)]
	[InlineData(1920, 240)]
	[InlineData(320, 1080)]
	public void StartupWindowsFitWithoutOverlappingIncludingTaskShadow(int width, int height)
	{
		const int titleHeight = 26;
		var workHeight = height - 32;
		var taskWidth = Math.Min(560, width - 32);
		var taskHeight = Math.Min(336, workHeight - titleHeight - 32);
		DesktopStartupLayout.Arrange(width, workHeight, titleHeight, taskWidth, taskHeight, true,
			out var tasks, out var progress);

		Assert.True(tasks.Width > 0 && tasks.Height > titleHeight);
		Assert.True(tasks.X >= 0 && tasks.Y >= 0);
		Assert.Equal(width - 8, tasks.X + tasks.Width + 4);
		Assert.Equal(workHeight - 8, tasks.Y + tasks.Height + 4);
		Assert.True(progress.X >= 0 && progress.Y >= 0);
		Assert.True(progress.X + progress.Width <= width);
		Assert.True(progress.Y + progress.Height <= workHeight);
		var taskWithShadow = new Rectangle(tasks.X, tasks.Y, tasks.Width + 4, tasks.Height + 4);
		Assert.True(taskWithShadow.Intersect(progress).IsEmpty);
		if (width >= 1280)
			Assert.True(tasks.X > progress.X + progress.Width);
	}

	[Fact]
	public void WithoutProgressTaskManagerStillStartsInLowerRight()
	{
		DesktopStartupLayout.Arrange(640, 448, 26, 560, 336, false, out var tasks, out var progress);
		Assert.True(progress.IsEmpty);
		Assert.Equal(640 - 8, tasks.X + tasks.Width + 4);
		Assert.Equal(448 - 8, tasks.Y + tasks.Height + 4);
	}
}
