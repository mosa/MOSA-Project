// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Desktop-owned independent shell windows and the retained boot console.</summary>
internal sealed class AdditionalTerminals
{
	private const WindowControls Controls = WindowControls.Close | WindowControls.Minimize;
	private readonly WindowManager manager;
	private readonly Compositor compositor;
	private readonly Taskbar taskbar;
	private readonly GlyphCache glyphs;
	private readonly Terminal[] terminals = new Terminal[8];
	private int columns;
	private int rows;
	private int displayWidth;
	private readonly Terminal boot;
	private readonly Terminal system;
	private Terminal active;
	private Terminal dragging;
	private Terminal resizing;
	private ResizeEdges resizeEdges;
	private int dragX;
	private int dragY;

	private sealed class Terminal
	{
		public ManagedWindow Window;
		public ConsoleSession Session;
		public ConsoleSnapshot Snapshot;
		public ConsoleRenderer Renderer;
		public readonly ConsoleScrollbar Scrollbar = new ConsoleScrollbar();
		public readonly char[] Input = new char[128];
		public int Length;
		public bool IsBoot;
		public bool IsSystem;
		public bool IsReadOnly => IsBoot || IsSystem;
	}

	public AdditionalTerminals(WindowManager manager, Compositor compositor, Taskbar taskbar, GlyphCache glyphs,
		int displayWidth, int columns, int rows, SystemConsoleLog systemLog)
	{
		this.manager = manager;
		this.compositor = compositor;
		this.taskbar = taskbar;
		this.glyphs = glyphs;
		this.columns = columns;
		this.rows = rows;
		this.displayWidth = displayWidth;
		boot = CreateTerminal(true, 36, 34);
		ScreenConsole.ReplayBootCapture(new WindowsConsoleOutput(boot.Session));
		manager.SetVisible(boot.Window, false);
		system = CreateTerminal(false, 48, 46, systemLog);
		manager.SetVisible(system.Window, false);
		taskbar.Add(system.Window, "System", 80);
	}

	public void ResizeDesktop(int width, int height)
	{
		dragging = null;
		resizing = null;
		displayWidth = width;
		columns = Math.Min(80, (width - 48 - ConsoleScrollbar.Width) / 8);
		rows = Math.Min(24, (height - 100) / 16);
		Fit(boot);
		Fit(system);
		foreach (var terminal in terminals)
			if (terminal != null)
				Fit(terminal);
	}

	private void Fit(Terminal terminal)
	{
		SetSize(terminal, Math.Min(terminal.Snapshot.Columns, (displayWidth - ConsoleScrollbar.Width) / 8),
			Math.Min(terminal.Snapshot.VisibleRows, (taskbar.SurfaceWindow.Y - WindowsDesktop.TitleHeight) / 16));
		manager.ConstrainToDesktop(terminal.Window, displayWidth, taskbar.SurfaceWindow.Y);
	}

	private void SetSize(Terminal terminal, int newColumns, int newRows)
	{
		if (terminal.Snapshot.Columns == newColumns && terminal.Snapshot.VisibleRows == newRows)
			return;
		terminal.Session.Resize(newColumns, newRows, 1024);
		manager.Resize(terminal.Window, newColumns * 8 + ConsoleScrollbar.Width, newRows * 16);
		terminal.Snapshot = new ConsoleSnapshot(newColumns, newRows);
		terminal.Renderer = new ConsoleRenderer(newColumns, newRows, glyphs);
		DrawTitle(terminal);
	}

	public bool HasFocus => active != null;

	public bool OpenBoot() => OpenConsole(boot, "Boot");

	public bool OpenSystem() => OpenConsole(system, "System");

	private bool OpenConsole(Terminal terminal, string label)
	{
		if (terminal.Window.Client.IsMinimized)
			manager.Restore(terminal.Window);
		if (!terminal.Window.Client.Visible)
		{
			if (!terminal.IsSystem && !HasRoom())
				return false;
			manager.SetVisible(terminal.Window, true);
			if (!terminal.IsSystem)
				taskbar.Add(terminal.Window, label, 88);
		}
		Focus(terminal);
		return true;
	}

	public bool OpenTerminal()
	{
		if (!HasRoom())
			return false;
		for (var i = 0; i < terminals.Length; i++)
		{
			if (terminals[i] != null)
				continue;
			var offset = 36 + i * 24;
			var terminal = CreateTerminal(false, Math.Min(offset, displayWidth - columns * 8 - ConsoleScrollbar.Width), offset - 6);
			terminals[i] = terminal;
			taskbar.Add(terminal.Window, "Terminal", 88);
			Write(terminal, "MOSA Nova terminal\nType help for commands.\n> ");
			Focus(terminal);
			return true;
		}
		return false;
	}

	private bool HasRoom()
	{
		var used = boot.Window.Client.Visible || boot.Window.Client.IsMinimized ? 1 : 0;
		foreach (var terminal in terminals)
			if (terminal != null)
				used++;
		return used < terminals.Length;
	}

	private Terminal CreateTerminal(bool isBoot, int x, int y, SystemConsoleLog systemLog = null)
	{
		var terminal = new Terminal
		{
			Window = manager.Create(systemLog != null ? "System Console" : isBoot ? "Boot Console" : "Terminal", x, y, columns * 8 + ConsoleScrollbar.Width, rows * 16, WindowsDesktop.TitleHeight, true),
			Session = systemLog != null ? systemLog.Session : new ConsoleSession(columns, rows, 1024, 0xFFFFFFFF, 0xFF101820),
			Snapshot = new ConsoleSnapshot(columns, rows),
			Renderer = new ConsoleRenderer(columns, rows, glyphs),
			IsBoot = isBoot,
			IsSystem = systemLog != null
		};
		if (systemLog != null)
			terminal.Session.Resize(columns, rows, 1024);
		Fit(terminal);
		DrawTitle(terminal);
		return terminal;
	}

	public void Defocus()
	{
		active = null;
		RedrawTitles();
	}

	private void Focus(Terminal terminal)
	{
		active = terminal;
		manager.Focus(terminal.Window);
		RedrawTitles();
		taskbar.Redraw();
	}

	private void RedrawTitles()
	{
		DrawTitle(boot);
		DrawTitle(system);
		foreach (var terminal in terminals)
			if (terminal != null)
				DrawTitle(terminal);
	}

	private void DrawTitle(Terminal terminal)
	{
		WindowTitleBar.Draw(terminal.Window, glyphs, terminal.IsSystem ? "System Console" : terminal.IsBoot ? "Boot Console" : "Nova Terminal", Controls);
		var title = terminal.Window.TitleBar;
		compositor.InvalidateClient(title, new Rectangle(0, 0, title.Client.Width, title.Client.Height));
	}

	public bool MouseDown(int x, int y, ManagedWindow taskbarTarget)
	{
		Terminal target = null;
		if (taskbarTarget != null)
			target = Find(taskbarTarget);
		else if (manager.TryHitTest(x, y, out var hit, out _, out _, out _))
			target = Find(hit);
		if (target == null)
			return false;
		if (taskbarTarget == system.Window)
			return OpenSystem();
		if (target.Window.Client.IsMinimized)
			manager.Restore(target.Window);
		Focus(target);
		var title = target.Window.TitleBar;
		if (compositor.HitTest(x, y) != title)
		{
			var client = target.Window.Client;
			if (compositor.HitTest(x, y) == client)
			{
				resizeEdges = WindowSizing.Hit(client, x, y);
				if (resizeEdges != ResizeEdges.None)
				{
					manager.ConstrainToDesktop(target.Window, displayWidth, taskbar.SurfaceWindow.Y);
					resizing = target;
				}
				else
					target.Scrollbar.MouseDown(target.Session, target.Snapshot, client.Client, x - client.X, y - client.Y);
			}
			return true;
		}
		switch (WindowTitleBar.HitTest(target.Window, Controls, x - title.X, y - title.Y))
		{
			case WindowTitleHit.Close:
				Close(target);
				break;
			case WindowTitleHit.Minimize:
				manager.Minimize(target.Window);
				active = null;
				taskbar.Redraw();
				break;
			case WindowTitleHit.Title:
				dragging = target;
				dragX = x - title.X;
				dragY = y - title.Y;
				break;
		}
		return true;
	}

	internal ResizeEdges ResizeCursor => resizing != null ? resizeEdges : ResizeEdges.None;

	internal ResizeEdges HitResize(Window hit, int x, int y)
	{
		if (hit == boot.Window.Client || hit == system.Window.Client)
			return WindowSizing.Hit(hit, x, y);
		foreach (var terminal in terminals)
			if (terminal != null && hit == terminal.Window.Client)
				return WindowSizing.Hit(hit, x, y);
		return ResizeEdges.None;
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
			var client = resizing.Window.Client;
			var newColumns = (resizeEdges & ResizeEdges.Right) != 0
				? (WindowSizing.Width(client, x, displayWidth, 96) - ConsoleScrollbar.Width) / 8 : resizing.Snapshot.Columns;
			var newRows = (resizeEdges & ResizeEdges.Bottom) != 0
				? WindowSizing.Height(client, y, taskbar.SurfaceWindow.Y, 48) / 16 : resizing.Snapshot.VisibleRows;
			SetSize(resizing, newColumns, newRows);
		}
		else if (dragging != null)
		{
			manager.Move(dragging.Window, x - dragX, y - dragY);
			manager.ConstrainToDesktop(dragging.Window, displayWidth, taskbar.SurfaceWindow.Y);
		}
		if (active != null && resizing == null)
			active.Scrollbar.MouseMove(active.Session, active.Snapshot, active.Window.Client.Client,
				y - active.Window.Client.Y, down);
	}

	private Terminal Find(ManagedWindow window)
	{
		if (boot.Window == window)
			return boot;
		if (system.Window == window)
			return system;
		foreach (var terminal in terminals)
			if (terminal != null && terminal.Window == window)
				return terminal;
		return null;
	}

	private void Close(Terminal terminal)
	{
		active = null;
		dragging = null;
		resizing = null;
		if (!terminal.IsSystem)
			taskbar.Remove(terminal.Window);
		if (terminal.IsReadOnly)
			manager.SetVisible(terminal.Window, false);
		else
		{
			manager.Close(terminal.Window);
			for (var i = 0; i < terminals.Length; i++)
				if (terminals[i] == terminal)
					terminals[i] = null;
		}
		taskbar.Redraw();
	}

	public void KeyPressed(Key key)
	{
		if (active == null)
			return;
		var terminal = active;
		if (key.KeyType == KeyType.PageUp)
			terminal.Session.ScrollBy(terminal.Snapshot.VisibleRows - 1);
		else if (key.KeyType == KeyType.PageDown)
			terminal.Session.ScrollBy(1 - terminal.Snapshot.VisibleRows);
		var c = key.Character;
		if (terminal.IsReadOnly)
			return;
		if (c >= ' ' || c == '\n' || c == '\b')
			terminal.Session.SetScrollback(0);
		if (c == '\n')
		{
			Write(terminal, "\n");
			var command = new string(terminal.Input, 0, terminal.Length);
			if (command == "clear")
				terminal.Session.Clear();
			else if (command == "help")
				Write(terminal, "Commands: help, clear\n" + Console.AppManager.ReportCommands + "\n");
			else if (command.Length != 0 && !Console.AppManager.ExecuteReport(command, text => Write(terminal, text)))
				Write(terminal, "Unknown command\n");
			terminal.Length = 0;
			Write(terminal, "> ");
		}
		else if (c == '\b' && terminal.Length > 0)
		{
			terminal.Length--;
			Write(terminal, "\b \b");
		}
		else if (c >= ' ' && terminal.Length < terminal.Input.Length)
		{
			terminal.Input[terminal.Length++] = c;
			if (!terminal.Session.Write(c))
				Mosa.Kernel.BareMetal.Debug.WriteLineM1("W", "nova", "terminal.input_rejected");
		}
	}

	private static void Write(Terminal terminal, string text)
	{
		if (!terminal.Session.Write(text))
			Mosa.Kernel.BareMetal.Debug.WriteLineM1("W", "nova", "terminal.output_rejected");
	}

	public void Render(bool cursorVisible)
	{
		Render(boot, cursorVisible);
		Render(system, cursorVisible);
		foreach (var terminal in terminals)
			if (terminal != null)
				Render(terminal, cursorVisible);
	}

	private void Render(Terminal terminal, bool cursorVisible)
	{
		var client = terminal.Window.Client;
		if (!client.Visible || compositor.IsFullyOccluded(client))
			return;
		terminal.Session.Capture(terminal.Snapshot);
		var changed = terminal.Renderer.Render(terminal.Snapshot, client.Client,
			!terminal.IsReadOnly && active == terminal && cursorVisible);
		if (!changed.IsEmpty)
			compositor.InvalidateClient(client, changed);
		var scrollDamage = terminal.Scrollbar.Draw(terminal.Snapshot, client.Client);
		WindowSizing.Draw(client.Client);
		if (!scrollDamage.IsEmpty)
			compositor.InvalidateClient(client, scrollDamage);
	}
}
