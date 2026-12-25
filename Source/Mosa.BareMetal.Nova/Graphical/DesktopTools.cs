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
	private readonly ManagedWindow performance;
	private readonly ManagedWindow memory;
	private readonly ManagedWindow monitor;
	private readonly ManagedWindow files;
	private readonly ManagedWindow stress;
	private readonly ManagedWindow mandelbrot;
	private readonly TaskManagerMetrics metrics = new TaskManagerMetrics();
	private readonly StressTestApp stressApp = new StressTestApp();
	private readonly MandelbrotApp mandelbrotApp = new MandelbrotApp();
	private CPUPerformanceMonitorApp performanceApp;
	private MemoryPerformanceMonitorApp memoryApp;
	private TaskMonitorApp monitorApp;
	private FileExplorerApp fileApp;
	private ManagedWindow dragging;
	private ManagedWindow resizing;
	private ResizeEdges resizeEdges;
	private int dragX;
	private int dragY;

	public DesktopTools(WindowManager manager, Compositor compositor, GlyphCache glyphs, Taskbar taskbar)
	{
		this.manager = manager;
		this.compositor = compositor;
		this.glyphs = glyphs;
		this.taskbar = taskbar;
		stress = Create("Stress Test Manager", "Stress", 104, clientHeight: Math.Min(400, taskbar.SurfaceWindow.Y - WindowsDesktop.TitleHeight - 32));
		monitor = Create("Threads Monitor", "Threads", 188, 72, centerLabel: true);
		performance = Create("CPU Performance Monitor", "CPU", 132, centerLabel: true);
		memory = Create("Memory Monitor", "Memory", 160, centerLabel: true);
		files = Create("File Explorer", "Files", 76);
		var imageWidth = Math.Min(400, compositor.Background.Width - 32);
		var imageHeight = Math.Min(imageWidth + 56, taskbar.SurfaceWindow.Y - WindowsDesktop.TitleHeight - 16);
		mandelbrot = manager.Create("Mandelbrot", 48, 48, imageWidth, imageHeight, WindowsDesktop.TitleHeight);
		manager.SetVisible(mandelbrot, false);
		manager.ConstrainToDesktop(mandelbrot, compositor.Background.Width, taskbar.SurfaceWindow.Y);
		taskbar.Add(mandelbrot, "Mandelbrot", 88, visible: false);
		taskbar.Redraw();
	}

	private ManagedWindow Create(string title, string label, int offset, int taskbarWidth = 64, bool centerLabel = false, int clientHeight = 0)
	{
		var window = manager.Create(title, offset, offset, ClientWidth, clientHeight == 0 ? ClientHeight : clientHeight, WindowsDesktop.TitleHeight, true);
		manager.SetVisible(window, false);
		manager.ConstrainToDesktop(window, compositor.Background.Width, taskbar.SurfaceWindow.Y);
		taskbar.Add(window, label, taskbarWidth, visible: true, pinned: true, centerLabel: centerLabel);
		return window;
	}

	private int ClientWidth => Math.Min(560, compositor.Background.Width - 32);
	private int ClientHeight => Math.Min(336, taskbar.SurfaceWindow.Y - WindowsDesktop.TitleHeight - 32);
	public bool HasFocus => performance.Client.IsFocused || memory.Client.IsFocused || monitor.Client.IsFocused || files.Client.IsFocused || stress.Client.IsFocused
		|| mandelbrot.Client.IsFocused;
	internal ManagedWindow PerformanceWindow => performance;
	internal ManagedWindow MemoryWindow => memory;
	internal ManagedWindow ThreadsWindow => monitor;

	public void OpenFileExplorer() => Open(files);
	public void OpenPerformanceMonitor() => Open(performance);
	public void OpenMemoryMonitor() => Open(memory);
	public void OpenThreadsMonitor() => Open(monitor);
	public void OpenStressTest() => Open(stress);

	public void OpenMandelbrot()
	{
		mandelbrotApp.Open();
		Open(mandelbrot);
	}

	private void Open(ManagedWindow window)
	{
		var explorer = window == files;
		if (explorer)
			fileApp ??= new FileExplorerApp();
		else if (window == performance)
			performanceApp ??= new CPUPerformanceMonitorApp(metrics);
		else if (window == memory)
			memoryApp ??= new MemoryPerformanceMonitorApp(metrics);
		else if (window == monitor)
		{
			WindowsDesktop.TraceStartup("Allocating thread monitor...");
			monitorApp ??= new TaskMonitorApp(metrics);
		}
		WindowsDesktop.TraceStartup("Sampling metrics...");
		metrics.SampleIfDue();
		WindowsDesktop.TraceStartup("Showing thread window...");
		if (window.Client.IsMinimized)
			manager.Restore(window);
		else
			manager.SetVisible(window, true);
		taskbar.SetEntryVisible(window, true);
		manager.Focus(window);
		WindowsDesktop.TraceStartup("Rendering thread monitor...");
		Render(window);
	}

	internal void UpdateStressCycle()
	{
		stressApp.Update();
		mandelbrotApp.Update();
	}

	public void RefreshTasks()
	{
		metrics.SampleIfDue();
		if (Mosa.Kernel.BareMetal.BootOptions.IsValue("startup-diagnostics", "1") && metrics.SampleCount % 5 == 0)
		{
			Mosa.Kernel.BareMetal.Debug.WriteLineM1("D", "nova", "metrics.sample", "samples", metrics.SampleCount, "cpu_percent", (ulong)metrics.CpuPercent);
			var unavailable = 0;
			for (var index = 0; index < metrics.HistoryCount; index++)
				if (metrics.CpuHistory[index] < 0)
					unavailable++;

			Mosa.Kernel.BareMetal.Debug.WriteLineM1("D", "nova", "metrics.history", "unavailable", (ulong)unavailable, "frames", compositor.FramesPresented);
		}

		taskbar.SetCpuUsage(metrics.CpuAvailable ? metrics.CpuPercent : null);
		if (performance.Client.Visible && !compositor.IsFullyOccluded(performance.Client))
			Render(performance);
		if (memory.Client.Visible && !compositor.IsFullyOccluded(memory.Client))
			Render(memory);
		if (monitor.Client.Visible && !compositor.IsFullyOccluded(monitor.Client))
			Render(monitor);
		if (stress.Client.Visible && !compositor.IsFullyOccluded(stress.Client))
			Render(stress);
		if (mandelbrot.Client.Visible && !compositor.IsFullyOccluded(mandelbrot.Client))
			Render(mandelbrot);
	}

	private void Render(ManagedWindow window)
	{
		var surface = window.Client.Client;
		if (window == files)
			fileApp.Render(surface, glyphs);
		else if (window == performance)
			performanceApp.Render(surface, glyphs);
		else if (window == memory)
			memoryApp.Render(surface, glyphs);
		else if (window == monitor)
			monitorApp.Render(surface, glyphs);
		else if (window == stress)
			stressApp.Render(surface, glyphs);
		else if (window == mandelbrot)
			mandelbrotApp.Render(surface, glyphs);
		WindowSizing.Draw(surface);
		compositor.InvalidateClient(window.Client, new Rectangle(0, 0, surface.Width, surface.Height));
	}

	public void RedrawTitles()
	{
		DrawTitle(performance);
		DrawTitle(memory);
		DrawTitle(monitor);
		DrawTitle(files);
		DrawTitle(stress);
		DrawTitle(mandelbrot);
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
		Resize(performance);
		Resize(memory);
		Resize(monitor);
		Resize(files);
		Resize(stress);
		Resize(mandelbrot);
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
		if (monitor.Client.IsFocused)
		{
			monitorApp.KeyPressed(key);
			Render(monitor);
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
		if (window != performance && window != memory && window != monitor && window != files && window != stress
			&& window != mandelbrot)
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
			resizeEdges = WindowSizing.Hit(window.Client, x, y);
			if (resizeEdges != ResizeEdges.None)
			{
				manager.ConstrainToDesktop(window, compositor.Background.Width, taskbar.SurfaceWindow.Y);
				resizing = window;
				return true;
			}
			if (window == files)
				fileApp.Click(localX, localY);
			else if (window == stress)
				stressApp.Click(localX, localY);
			else if (window == monitor)
				monitorApp.Click(localX, localY);
			else if (window == mandelbrot)
				mandelbrotApp.Click(localX, localY, window.Client.Client.Width, window.Client.Client.Height);
			Render(window);
			return true;
		}
		switch (WindowTitleBar.HitTest(window, Controls, localX, localY))
		{
			case WindowTitleHit.Close:
				manager.SetVisible(window, false);
				if (window == mandelbrot)
				{
					mandelbrotApp.Close();
					taskbar.SetEntryVisible(window, false);
				}
				if (window == files)
					fileApp = null;
				else if (window == stress)
					stressApp.Stop();
				else if (window == performance)
					performanceApp = null;
				else if (window == memory)
					memoryApp = null;
				else if (window == monitor)
					monitorApp = null;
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

	internal ResizeEdges ResizeCursor => resizing != null ? resizeEdges : ResizeEdges.None;

	internal ResizeEdges HitResize(Window hit, int x, int y) =>
		hit == performance.Client || hit == memory.Client || hit == monitor.Client || hit == files.Client || hit == stress.Client
		|| hit == mandelbrot.Client
			? WindowSizing.Hit(hit, x, y) : ResizeEdges.None;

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
			var imageWindow = resizing == mandelbrot;
			var width = (resizeEdges & ResizeEdges.Right) != 0 ? WindowSizing.Width(client, x, compositor.Background.Width, imageWindow ? 160 : 400) : client.Client.Width;
			var height = (resizeEdges & ResizeEdges.Bottom) != 0 ? WindowSizing.Height(client, y, taskbar.SurfaceWindow.Y, imageWindow ? 160 : 200) : client.Client.Height;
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
