// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal sealed class DesktopTools
{
	private const WindowControls Controls = WindowControls.Close | WindowControls.Minimize;
	private readonly WindowManager manager;
	private readonly Compositor compositor;
	private readonly GlyphCache glyphs;
	private readonly Taskbar taskbar;
	private readonly ManagedWindow tasks;
	private readonly ManagedWindow performance;
	private readonly ManagedWindow files;
	private readonly ManagedWindow stress;
	private readonly TaskManagerMetrics metrics = new TaskManagerMetrics();
	private readonly StressTestApp stressApp = new StressTestApp();
	private TaskManagerApp taskApp;
	private CPUPerformanceMonitorApp performanceApp;
	private FileExplorerApp fileApp;
	private ManagedWindow dragging;
	private ManagedWindow resizing;
	private int dragX;
	private int dragY;

	public DesktopTools(WindowManager manager, Compositor compositor, GlyphCache glyphs, Taskbar taskbar)
	{
		this.manager = manager;
		this.compositor = compositor;
		this.glyphs = glyphs;
		this.taskbar = taskbar;
		stress = Create("Stress Test Manager", "Stress", 104);
		tasks = Create("Task Manager", "Tasks", 48);
		performance = Create("CPU Performance Monitor", "CPU Perf", 132, 88);
		files = Create("File Explorer", "Files", 76);
		taskbar.Redraw();
	}

	private ManagedWindow Create(string title, string label, int offset, int taskbarWidth = 64)
	{
		var window = manager.Create(title, offset, offset, ClientWidth, ClientHeight, WindowsDesktop.TitleHeight, true);
		manager.SetVisible(window, false);
		manager.ConstrainToDesktop(window, compositor.Background.Width, taskbar.SurfaceWindow.Y);
		taskbar.Add(window, label, taskbarWidth, visible: true, pinned: true);
		return window;
	}

	private int ClientWidth => Math.Min(560, compositor.Background.Width - 32);
	private int ClientHeight => Math.Min(336, taskbar.SurfaceWindow.Y - WindowsDesktop.TitleHeight - 32);
	public bool HasFocus => tasks.Client.IsFocused || performance.Client.IsFocused || files.Client.IsFocused || stress.Client.IsFocused;
	internal ManagedWindow TaskWindow => tasks;

	public void Open(bool explorer) => Open(explorer ? files : tasks);
	public void OpenPerformanceMonitor() => Open(performance);

	private void Open(ManagedWindow window)
	{
		var explorer = window == files;
		if (explorer)
			fileApp ??= new FileExplorerApp();
		else if (window == tasks)
			taskApp ??= new TaskManagerApp(metrics);
		else if (window == performance)
			performanceApp ??= new CPUPerformanceMonitorApp(metrics);
		metrics.SampleIfDue();
		if (window.Client.IsMinimized)
			manager.Restore(window);
		else
			manager.SetVisible(window, true);
		taskbar.SetEntryVisible(window, true);
		manager.Focus(window);
		Render(window);
	}

	public void RefreshTasks()
	{
		metrics.SampleIfDue();
		taskbar.SetCpuUsage(metrics.CpuAvailable ? metrics.CpuPercent : null);
		if (tasks.Client.Visible && !compositor.IsFullyOccluded(tasks.Client))
			Render(tasks);
		if (performance.Client.Visible && !compositor.IsFullyOccluded(performance.Client))
			Render(performance);
		if (stress.Client.Visible && !compositor.IsFullyOccluded(stress.Client))
			Render(stress);
	}

	private void Render(ManagedWindow window)
	{
		var surface = window.Client.Client;
		if (window == files)
			fileApp.Render(surface, glyphs);
		else if (window == performance)
			performanceApp.Render(surface, glyphs);
		else if (window == stress)
			stressApp.Render(surface, glyphs);
		else
			taskApp.Render(surface, glyphs);
		WindowSizing.Draw(surface);
		compositor.InvalidateClient(window.Client, new Rectangle(0, 0, surface.Width, surface.Height));
	}

	public void RedrawTitles()
	{
		DrawTitle(tasks);
		DrawTitle(performance);
		DrawTitle(files);
		DrawTitle(stress);
	}

	private void DrawTitle(ManagedWindow window)
	{
		var title = window.TitleBar;
		if (!title.Visible)
			return;
		WindowTitleBar.Draw(window, glyphs, title.Title, Controls);
		compositor.InvalidateClient(title, new Rectangle(0, 0, title.Client.Width, title.Client.Height));
	}

	public void Resize()
	{
		dragging = null;
		resizing = null;
		Resize(tasks);
		Resize(performance);
		Resize(files);
		Resize(stress);
	}

	private void Resize(ManagedWindow window)
	{
		var width = Math.Min(window.Client.Client.Width, compositor.Background.Width);
		var height = Math.Min(window.Client.Client.Height, taskbar.SurfaceWindow.Y - WindowsDesktop.TitleHeight);
		if (window.Client.Client.Width != width || window.Client.Client.Height != height)
			manager.Resize(window, width, height);
		manager.ConstrainToDesktop(window, compositor.Background.Width, taskbar.SurfaceWindow.Y);
		if (window.Client.Visible)
			Render(window);
		DrawTitle(window);
	}

	public void KeyPressed(Key key)
	{
		if (tasks.Client.IsFocused)
		{
			taskApp.KeyPressed(key);
			Render(tasks);
		}
		else if (files.Client.IsFocused)
		{
			fileApp.KeyPressed(key);
			Render(files);
		}
		else if (stress.Client.IsFocused)
		{
			stressApp.KeyPressed(key);
			Render(stress);
		}
	}

	public bool MouseDown(ManagedWindow window, Window hit, int x, int y)
	{
		if (window != tasks && window != performance && window != files && window != stress)
			return false;
		if (hit == taskbar.SurfaceWindow)
		{
			Open(window);
			return true;
		}
		manager.Focus(window);
		var localX = x - hit.X;
		var localY = y - hit.Y;
		if (hit == window.Client)
		{
			if (WindowSizing.Hit(window.Client, x, y))
			{
				manager.ConstrainToDesktop(window, compositor.Background.Width, taskbar.SurfaceWindow.Y);
				resizing = window;
				return true;
			}
			if (window == files)
				fileApp.Click(localX, localY);
			else if (window == stress)
				stressApp.Click(localX, localY);
			else if (window == tasks)
				taskApp.Click(localX, localY);
			Render(window);
			return true;
		}
		switch (WindowTitleBar.HitTest(window, Controls, localX, localY))
		{
			case WindowTitleHit.Close:
				manager.SetVisible(window, false);
				if (window == files)
					fileApp = null;
				else if (window == stress)
					StressTestApp.SetAll(false);
				else if (window == performance)
					performanceApp = null;
				else
					taskApp = null;
				break;
			case WindowTitleHit.Minimize:
				manager.Minimize(window);
				break;
			case WindowTitleHit.Title:
				dragging = window;
				dragX = localX;
				dragY = localY;
				break;
		}
		return true;
	}

	public void MouseMove(int x, int y, bool down)
	{
		if (!down)
		{
			dragging = null;
			resizing = null;
		}
		else if (resizing != null)
		{
			var client = resizing.Client;
			var width = WindowSizing.Width(client, x, compositor.Background.Width, 400);
			var height = WindowSizing.Height(client, y, taskbar.SurfaceWindow.Y, 200);
			if (width != client.Client.Width || height != client.Client.Height)
			{
				manager.Resize(resizing, width, height);
				Render(resizing);
				DrawTitle(resizing);
			}
		}
		else if (dragging != null)
		{
			manager.Move(dragging, x - dragX, y - dragY);
			manager.ConstrainToDesktop(dragging, compositor.Background.Width, taskbar.SurfaceWindow.Y);
		}
	}
}
