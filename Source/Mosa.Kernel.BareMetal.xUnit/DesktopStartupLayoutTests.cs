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
	public void ThreeMonitorsAndProgressFitInTheirCorners(int width, int height)
	{
		const int titleHeight = 26;
		var workHeight = height - 32;
		DesktopStartupLayout.ArrangeMonitors(width, workHeight, titleHeight, true,
			out var threads, out var memory, out var cpu, out var progress);

		Assert.Equal(cpu.Y + cpu.Height + 4 + 8, threads.Y);
		Assert.True(threads.Y + threads.Height + 4 <= workHeight - 8);
		Assert.Equal(width - 8, threads.X + threads.Width + 4);
		Assert.Equal(8, memory.X);
		Assert.Equal(workHeight - 8, memory.Y + memory.Height + 4);
		Assert.Equal(width - 8, cpu.X + cpu.Width + 4);
		Assert.Equal(DesktopArchitectureLabel.Top + DesktopArchitectureLabel.Height + 4, cpu.Y);
		Assert.True(threads.Width > 0 && threads.Height > titleHeight);
		Assert.True(memory.Width > 0 && memory.Height > titleHeight);
		Assert.True(cpu.Width > 0 && cpu.Height > titleHeight);
		var windows = new[] { threads, memory, cpu };
		for (var index = 0; index < windows.Length; index++)
		{
			var window = windows[index];
			var shadow = new Rectangle(window.X, window.Y, window.Width + 4, window.Height + 4);
			Assert.True(shadow.Intersect(progress).IsEmpty);
			for (var other = index + 1; other < windows.Length; other++)
				Assert.True(shadow.Intersect(windows[other]).IsEmpty);
		}
		Assert.Equal(DesktopArchitectureLabel.Top + DesktopArchitectureLabel.Height + 4, progress.Y);
		Assert.True(progress.X >= 0 && progress.Y >= 0);
		Assert.True(progress.X + progress.Width <= width);
		Assert.True(progress.Y + progress.Height <= workHeight);
		var progressShadow = new Rectangle(progress.X, progress.Y, progress.Width + 4, progress.Height + 4);
		foreach (var window in windows)
			Assert.True(progressShadow.Intersect(window).IsEmpty);
	}

	[Fact]
	public void ThreeMonitorsDoNotRequireWallpaperProgress()
	{
		DesktopStartupLayout.ArrangeMonitors(1280, 688, 26, false,
			out _, out _, out _, out var progress);
		Assert.True(progress.IsEmpty);
	}

	[Theory]
	[InlineData(320, 240)]
	[InlineData(640, 480)]
	[InlineData(1280, 720)]
	[InlineData(1920, 1080)]
	[InlineData(1920, 240)]
	[InlineData(320, 1080)]
	public void StartupWindowsFitWithoutOverlappingIncludingMonitorShadow(int width, int height)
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
	public void WithoutProgressMonitorStillStartsInLowerRight()
	{
		DesktopStartupLayout.Arrange(640, 448, 26, 560, 336, false, out var tasks, out var progress);
		Assert.True(progress.IsEmpty);
		Assert.Equal(640 - 8, tasks.X + tasks.Width + 4);
		Assert.Equal(448 - 8, tasks.Y + tasks.Height + 4);
	}
}
