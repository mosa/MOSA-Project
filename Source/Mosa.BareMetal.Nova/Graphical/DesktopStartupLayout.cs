// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal static class DesktopStartupLayout
{
	internal const int ProgressHeight = 48;

	internal static void Arrange(int width, int workHeight, int titleHeight, int taskWidth, int taskHeight,
		bool showProgress, out Rectangle tasks, out Rectangle progress)
	{
		const int margin = 8;
		const int shadow = 4;
		taskWidth = Math.Min(taskWidth, width - margin * 2 - shadow);
		var progressWidth = Math.Min(320, width - margin * 2);
		var sideBySide = showProgress && taskWidth + progressWidth + margin * 3 <= width;
		if (showProgress && !sideBySide)
			taskHeight = Math.Min(taskHeight, workHeight - margin * 3 - titleHeight * 2 - ProgressHeight);
		var taskX = width - margin - shadow - taskWidth;
		var taskY = workHeight - margin - shadow - titleHeight - taskHeight;
		tasks = new Rectangle(taskX, taskY, taskWidth, taskHeight + titleHeight);
		progress = showProgress ? new Rectangle(margin, margin, progressWidth, ProgressHeight + titleHeight) : default;
	}
}
