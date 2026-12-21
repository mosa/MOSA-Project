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
	private readonly ManagedWindow files;
	private TaskManagerApp taskApp;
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
		tasks = Create("Task Manager", "Tasks", 48);
		files = Create("File Explorer", "Files", 76);
	}

	private ManagedWindow Create(string title, string label, int offset)
	{
		var window = manager.Create(title, offset, offset, ClientWidth, ClientHeight, WindowsDesktop.TitleHeight, true);
		manager.SetVisible(window, false);
		manager.ConstrainToDesktop(window, compositor.Background.Width, taskbar.SurfaceWindow.Y);
		taskbar.Add(window, label, 64, pinned: true);
		return window;
	}

	private int ClientWidth => Math.Min(560, compositor.Background.Width - 32);
	private int ClientHeight => Math.Min(336, taskbar.SurfaceWindow.Y - WindowsDesktop.TitleHeight - 32);
	public bool HasFocus => tasks.Client.IsFocused || files.Client.IsFocused;

	public void Open(bool explorer)
	{
		var window = explorer ? files : tasks;
		if (explorer)
			fileApp ??= new FileExplorerApp();
		else
			taskApp ??= new TaskManagerApp();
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
		if (tasks.Client.Visible && !compositor.IsFullyOccluded(tasks.Client))
			Render(tasks);
	}

	private void Render(ManagedWindow window)
	{
		var surface = window.Client.Client;
		if (window == files)
			fileApp.Render(surface, glyphs);
		else
			taskApp.Render(surface, glyphs);
		WindowSizing.Draw(surface);
		compositor.InvalidateClient(window.Client, new Rectangle(0, 0, surface.Width, surface.Height));
	}

	public void RedrawTitles()
	{
		DrawTitle(tasks);
		DrawTitle(files);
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
		Resize(files);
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
	}

	public bool MouseDown(ManagedWindow window, Window hit, int x, int y)
	{
		if (window != tasks && window != files)
			return false;
		if (hit == taskbar.SurfaceWindow)
		{
			Open(window == files);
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
			else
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
