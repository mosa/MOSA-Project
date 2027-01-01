// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.IO;
using Mosa.DeviceSystem.Fonts;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Graphics;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Keyboard;
using Mosa.DeviceSystem.Mouse;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Opt-in x86 framebuffer demonstration of the Windows compositor.</summary>
internal static class WindowsDesktop
{
	internal const int TitleHeight = 26;
	private const int DockHeight = 32;
	private const int MenuHeight = 200;
	private static readonly SystemConsoleLog systemLog = new SystemConsoleLog();
	private static Surface startupPanel;
	private static GlyphCache startupGlyphs;
	private static Rectangle[] startupDamage;
	private static IDisplay startupTraceDisplay;
	private static ulong graphicsBenchmarkSink;

	internal static void TraceStartup(string message)
	{
		if (startupTraceDisplay != null)
			ShowProgress(startupTraceDisplay, message, 3);
	}

	public static void ShowLaunching()
	{
		if (MultibootDisplay.TryCreate(out var display))
			ShowProgress(display, "Desktop launching...", 0);
		else
			Debug.WriteLineM1("W", "nova", "startup.framebuffer_unavailable");
		ReportStatus("Desktop launching.");
	}

	public static void ShowStartup()
	{
		ReportStatus("Kernel ready; desktop starting.");
		if (!Platform.TryGetUptime(out _))
			ReportStatus("Warning: boot uptime clock unavailable.");
		if (MultibootDisplay.TryCreate(out var display))
			ShowProgress(display, "Starting desktop...", 0);
		else
			Debug.WriteLineM1("W", "nova", "startup.framebuffer_unavailable");
	}

	private static void ShowProgress(IDisplay display, string message, int step)
	{
		startupPanel ??= new Surface(320, 80, 320);
		startupGlyphs ??= new GlyphCache(new Font());
		startupDamage ??= new[] { new Rectangle(0, 0, 320, 80) };
		startupPanel.Fill(0, 0, 320, 80, 0xFF101820);
		DrawText(startupPanel, startupGlyphs, 16, 8, "MOSA Nova", 0xFFFFFFFF);
		DrawText(startupPanel, startupGlyphs, 16, 32, message, 0xFFFFFFFF);
		startupPanel.Fill(16, 60, 288, 8, 0xFF384050);
		startupPanel.Fill(16, 60, 72 * (step + 1), 8, 0xFF55FF55);
		display.Present(startupPanel, startupDamage, 1);
		Debug.WriteLineM1("D", "nova", "startup.progress", "message", message);
	}

	private static void ReportStatus(string message)
	{
		var available = Platform.TryGetUptime(out var tenths);
		var entry = systemLog.Write(available ? tenths : null, message);
		Debug.WriteLineM1("I", "nova", "status.update", "message", entry);
	}

	internal static void ReportNetworkConfiguration(uint address, uint gateway, uint dns)
	{
		ReportStatus("DHCP address: " + SystemConsoleLog.FormatIPv4(address));
		ReportStatus("Gateway: " + (gateway == 0 ? "unavailable" : SystemConsoleLog.FormatIPv4(gateway)));
		ReportStatus("DNS server: " + (dns == 0 ? "unavailable" : SystemConsoleLog.FormatIPv4(dns)));
	}

	private sealed class Font : IGlyphSource
	{
		private readonly ASC16Font font = new ASC16Font();

		public byte GetRow(char character, int row) => font.GetRow(character, row);
	}

	public static void Start()
	{
		var forceVirtio = BootOptions.IsValue("windowsdisplay", "virtio");
		var forceRamfb = BootOptions.IsValue("windowsdisplay", "ramfb");
		var automatic = BootOptions.IsValue("windowsdisplay", "auto")
			|| Platform.GetPlatformArchitecture() == PlatformArchitecture.X86 && !BootOptions.Contains("windowsdisplay=");
		if (BootOptions.Contains("windowsdisplay=") && !forceVirtio && !forceRamfb && !automatic
			&& !BootOptions.IsValue("windowsdisplay", "multiboot"))
		{
			Debug.WriteLineM1("E", "nova", "display.option_unsupported");
			HAL.Abort("Nova Windows: unsupported windowsdisplay option.");
			return;
		}
		var graphics = forceVirtio || automatic ? FindVirtioDisplay() : null;
		IDisplay display;
		if (graphics != null)
		{
			if (graphics is Mosa.DeviceDriver.VirtIO.Devices.VirtIOGPU virtio)
				virtio.StatusMessage = ReportStatus;
			// VirtIO currently needs a full-frame transfer for non-origin damage.
			var hasBootMode = MultibootDisplay.TryCreate(out var bootMode);
			display = new GraphicsDeviceDisplay(graphics, hasBootMode ? bootMode.Width : 640,
				hasBootMode ? bootMode.Height : 480, requiresFullFrameTransfer: true);
			Debug.WriteLineM1("I", "nova", "display.backend", "backend", "virtio");
		}
		else if (forceVirtio)
		{
			HAL.Abort("Nova Windows requires an online VirtIO GPU for windowsdisplay=virtio.");
			return;
		}
		else if (forceRamfb && LinearFramebufferDisplay.TryCreate(out var ramfbDisplay))
		{
			display = ramfbDisplay;
			Debug.WriteLineM1("I", "nova", "display.backend", "backend", "ramfb");
		}
		else if (forceRamfb)
		{
			Debug.WriteLineM1("E", "nova", "display.ramfb_unavailable");
			HAL.Abort("Nova Windows requires a configured ramfb for windowsdisplay=ramfb.");
			return;
		}
		else if (MultibootDisplay.TryCreate(out var multibootDisplay))
		{
			display = multibootDisplay;
			Debug.WriteLineM1("I", "nova", "display.backend", "backend", "multiboot");
		}
		else if (LimineDisplay.TryCreate(out var limineDisplay))
		{
			display = limineDisplay;
			Debug.WriteLineM1("I", "nova", "display.backend", "backend", "limine");
		}
		else
		{
			Debug.WriteLineM1("E", "nova", "display.framebuffer_unavailable");
			HAL.Abort("Nova Windows framebuffer unavailable.");
			return;
		}
		if (display.Width < 320 || display.Height < 240)
		{
			Debug.WriteLineM1("E", "nova", "display.framebuffer_too_small", "width", (ulong)display.Width, "height", (ulong)display.Height);
			HAL.Abort("Nova Windows requires a framebuffer of at least 320x240.");
			return;
		}

		Debug.WriteLineM1("I", "nova", "display.resolution", "width", (ulong)display.Width, "height", (ulong)display.Height);
		ReportStatus("Display: " + (graphics != null ? "VirtIO GPU" : display is LimineDisplay ? "Limine framebuffer" :
			display is LinearFramebufferDisplay ? "ramfb framebuffer" : "Multiboot framebuffer")
			+ ", initial size " + display.Width + "x" + display.Height);
		ShowProgress(display, "Loading wallpaper...", 1);
		var compositor = new Compositor(display);
		NovaBitmap bitmap = null;
		var proceduralWallpaper = !BootOptions.IsValue("wallpaper", "gradient")
			&& !BootOptions.IsValue("wallpaper", "nova")
			&& !BootOptions.IsValue("wallpaper", "off");
		if (BootOptions.IsValue("wallpaper", "nova"))
		{
			var data = File.ReadAllBytes("NOVA.BMP");
			if (!NovaBitmap.TryCreate(data, out bitmap, out _))
			{
				ShowProgress(display, "Wallpaper unavailable!", 1);
				HAL.Abort("Nova Windows requires a valid NOVA.BMP wallpaper.");
				return;
			}
			ShowProgress(display, "Drawing wallpaper...", 2);
			bitmap.DrawTo(compositor.Background);
		}
		else
			WallpaperPresentation.FillStartup(compositor.Background);

		if (BootOptions.IsValue("wallpaper-only", "1"))
		{
			if (proceduralWallpaper)
			{
				compositor.Render();
				RenderWallpaper(compositor.Background);
			}
			ShowWallpaper(display, compositor, bitmap, proceduralWallpaper);
			return;
		}

		ShowProgress(display, "Creating windows...", 3);
		var startupTrace = BootOptions.IsValue("gui-startup-trace", "1");
		startupTraceDisplay = startupTrace ? display : null;
		var manager = new WindowManager(compositor);
		var glyphs = new GlyphCache(new Font());
		compositor.Add(DesktopArchitectureLabel.Create(Platform.GetPlatformArchitecture()));
		var columns = Math.Min(80, (display.Width - 48 - ConsoleScrollbar.Width) / 8);
		var rows = Math.Min(24, (display.Height - 100) / 16);
		if (startupTrace) ShowProgress(display, "Creating terminal...", 3);
		var terminalWindow = manager.Create("Terminal", 20, 18, columns * 8 + ConsoleScrollbar.Width, rows * 16, TitleHeight, true);
		var aboutWindow = manager.Create("About Nova", 60, 82, Math.Min(320, display.Width - 80), Math.Min(264, display.Height - 120), TitleHeight, true);
		var client = terminalWindow.Client;
		var title = terminalWindow.TitleBar;
		var about = aboutWindow.Client;
		var aboutTitle = aboutWindow.TitleBar;
		if (startupTrace) ShowProgress(display, "Drawing about...", 3);
		DrawAbout(about, glyphs);
		if (startupTrace) ShowProgress(display, "Creating taskbar...", 3);
		var taskbar = new Taskbar(compositor, glyphs, 0, display.Height - DockHeight, display.Width, DockHeight);
		taskbar.SetCpuUsage(null);
		if (startupTrace) ShowProgress(display, "Reading clock...", 3);
		var hasTime = Platform.TryGetTime(out var time);
		taskbar.SetClock(hasTime ? time.Hour : 0, hasTime ? time.Minute : 0);
		var terminals = new AdditionalTerminals(manager, compositor, taskbar, glyphs, display.Width, columns, rows, systemLog);
		taskbar.Add(terminalWindow, "Terminal", 88);
		taskbar.Add(aboutWindow, "About", 80, false);
		if (startupTrace) ShowProgress(display, "Creating tools...", 3);
		var tools = new DesktopTools(manager, compositor, glyphs, taskbar);
		if (startupTrace) ShowProgress(display, "Creating menu...", 3);
		var menu = new StartMenu(compositor, glyphs, "Nova", 0, display.Height - DockHeight - MenuHeight, 220, MenuHeight, itemHeight: 16);
		menu.Add("CPU Performance Monitor");
		menu.Add("Memory Monitor");
		menu.Add("Threads Monitor");
		menu.Add("Stress Test Manager");
		menu.Add("File Explorer");
		menu.Add("Mandelbrot");
		menu.Add("New terminal");
		menu.Add("Main terminal");
		menu.Add("Boot console");
		menu.Add("System console");
		menu.Add("About");
		menu.Redraw();
		if (startupTrace) ShowProgress(display, "Creating cursors...", 3);
		var pointer = MousePointer.CreateArrow();
		var resizeHorizontal = MousePointer.CreateResize(true, false);
		var resizeVertical = MousePointer.CreateResize(false, true);
		var resizeDiagonal = MousePointer.CreateResize(true, true);
		var cursorShape = ResizeEdges.None;
		var cursor = new Window("Cursor", 0, 0, pointer.Width, pointer.Height, WindowLayer.Cursor);
		cursor.Client.Blit(pointer, 0, 0, 0, 0, pointer.Width, pointer.Height);
		manager.SetVisible(aboutWindow, false);
		manager.Minimize(terminalWindow);
		compositor.Add(cursor);
		Window active = null;
		ManagedWindow wallpaperWindow = null;
		if (proceduralWallpaper)
		{
			wallpaperWindow = manager.Create("Generating background", 0, 0, Math.Min(320, display.Width - 16), 48, TitleHeight);
			DrawWallpaperProgress(wallpaperWindow, glyphs, 0);
		}
		if (startupTrace) ShowProgress(display, "Arranging monitors...", 3);
		ArrangeStartupMonitors(manager, tools, wallpaperWindow, display.Width, taskbar.SurfaceWindow.Y);
		if (wallpaperWindow != null)
			DrawWallpaperProgress(wallpaperWindow, glyphs, 0);
		if (startupTrace) ShowProgress(display, "Opening threads...", 3);
		tools.OpenThreadsMonitor();
		startupTraceDisplay = null;
		if (startupTrace) ShowProgress(display, "Opening CPU monitor...", 3);
		tools.OpenPerformanceMonitor();
		tools.RedrawTitles();
		Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, active);

		if (startupTrace) ShowProgress(display, "Creating console...", 3);
		var session = new ConsoleSession(columns, rows, 1024, 0xFFFFFFFF, 0xFF101820);
		var snapshot = new ConsoleSnapshot(columns, rows);
		var renderer = new ConsoleRenderer(columns, rows, glyphs);
		var scrollbar = new ConsoleScrollbar();
		ScreenConsole.SetOutput(new WindowsConsoleOutput(session));
		var consoleInput = new WindowsConsoleInput(session);
		ScreenConsole.SetInput(consoleInput);
		Write(session, "MOSA Nova graphical terminal\nType help for commands.\n> ");
		var input = new char[128];
		var length = 0;
		if (startupTrace) ShowProgress(display, "Initializing mouse...", 3);
		var service = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>();
		var devices = service == null ? null : service.GetDevices<IMouseDevice>(DeviceStatus.Online);
		IMouseDevice mouse = null;
		if (devices != null)
			foreach (var candidate in devices)
			{
				if (candidate.DeviceDriver is Mosa.DeviceDriver.VirtIO.Devices.VirtIOInputMouse)
				{
					mouse = (IMouseDevice)candidate.DeviceDriver;
					break;
				}
				mouse ??= (IMouseDevice)candidate.DeviceDriver;
			}
		if (mouse != null)
			mouse.SetScreenResolution((uint)display.Width, (uint)display.Height);
		else
		{
			Debug.WriteLineM1("W", "nova", "input.mouse_unavailable");
			ReportStatus("Warning: mouse unavailable.");
		}
		var lastMouseX = 0;
		var lastMouseY = 0;
		var held = false;
		Window dragTitle = null;
		Window dragClient = null;
		var resizing = ResizeEdges.None;
		var resizingAbout = ResizeEdges.None;
		var dragX = 0;
		var dragY = 0;
		var maximized = false;
		var restoreX = 0;
		var restoreY = 0;
		var restoreColumns = 0;
		var restoreRows = 0;
		if (startupTrace) ShowProgress(display, "Reading frame clock...", 3);
		var frequency = Platform.GetPerformanceCounterFrequency();
		var counterMask = Platform.GetPerformanceCounterMask();
		var blinkInterval = frequency / 2;
		var frameInterval = frequency / 60;
		var lastBlink = frequency != 0 ? Platform.ReadPerformanceCounter() : 0;
		var lastFrame = lastBlink;
		var lastSample = lastBlink;
		var firstFrame = true;
		var desktopPresented = false;
		var resizePending = false;
		var cursorVisible = true;
		var wallpaperWorkerStarted = false;
		var wallpaperNeeded = proceduralWallpaper;
		var wallpaperReady = false;
		var showWallpaperStages = true;
		var displayedProgress = 0;
		Debug.WriteLineM1("I", "nova", "desktop.started");
		Debug.WriteLineM1("I", "nova", "desktop.processors_online", "count", (ulong)Environment.ProcessorCount);
		if (startupTrace) ShowProgress(display, "Starting event loop...", 3);

		for (;;)
		{
			if (wallpaperWorkerStarted)
			{
				var completed = WallpaperWorker.TakeUpdate(out var finished);
				if (completed != null)
				{
					if (completed.Width == display.Width && completed.Height == display.Height && !wallpaperNeeded)
					{
						if (finished || showWallpaperStages)
						{
							compositor.Background.Blit(completed, 0, 0, 0, 0, completed.Width, completed.Height);
							compositor.Invalidate(new Rectangle(0, 0, completed.Width, completed.Height));
						}
						if (finished)
						{
							wallpaperReady = true;
							manager.SetVisible(wallpaperWindow, false);
							Debug.WriteLineM1("I", "nova", "wallpaper.ready", "mode", "procedural");
							ReportStatus(SystemConsoleLog.WallpaperReadyMessage(WallpaperWorker.CreationTenths));
						}
						else
							Debug.WriteLineM1("D", "nova", "wallpaper.stage.presented", "progress", (ulong)WallpaperWorker.Progress);
					}
					else
						wallpaperNeeded = true;
					WallpaperWorker.ReleaseUpdate(finished);
				}
				if (wallpaperNeeded && WallpaperWorker.Request(display.Width, display.Height, showWallpaperStages))
					wallpaperNeeded = false;
				var progress = wallpaperNeeded ? 0 : WallpaperWorker.Progress;
				if (wallpaperWindow.Client.Visible && progress != displayedProgress)
				{
					DrawWallpaperProgress(wallpaperWindow, glyphs, progress);
					compositor.InvalidateClient(wallpaperWindow.Client, new Rectangle(0, 0, wallpaperWindow.Client.Client.Width, wallpaperWindow.Client.Client.Height));
					displayedProgress = progress;
				}
			}
			var key = Kernel.BareMetal.Kernel.Keyboard == null
				? null : Kernel.BareMetal.Kernel.Keyboard.GetKeyPressed(false, true);
			var activity = key != null;
			if (key != null && menu.Visible)
			{
				if (key.Character == (char)27)
					menu.SetVisible(false);
			}
			else if (key != null && tools.HasFocus)
				tools.KeyPressed(key);
			else if (key != null && terminals.HasFocus)
				terminals.KeyPressed(key);
			else if (key != null && active == client)
			{
				if (key.KeyType == KeyType.PageUp)
					session.ScrollBy(rows - 1);
				else if (key.KeyType == KeyType.PageDown)
					session.ScrollBy(1 - rows);
				var c = key.Character;
				if (c >= ' ' || c == '\n' || c == '\b')
					session.SetScrollback(0);
				var consumed = consoleInput.Accept(c);
				if (!consumed && c == '\n')
				{
					Write(session, "\n");
					var command = new string(input, 0, length);
					if (command == "clear")
						session.Clear();
					else if (command == "help")
						Write(session, "Commands: help, clear, console, bench\n" + Console.AppManager.ReportCommands + "\n");
					else if (command == "bench")
					{
						Write(session, "Running terminal benchmark; please wait...\n");
						session.Capture(snapshot);
						var progress = renderer.Render(snapshot, client.Client, false);
						if (!progress.IsEmpty)
							compositor.InvalidateClient(client, progress);
						compositor.Render();
						Benchmark(session, snapshot, compositor, client, display, glyphs, counterMask);
					}
					else if (command == "console")
					{
						ScreenConsole.SetForground(ScreenColor.BrightGreen);
						System.Console.WriteLine("Screen console output");
						ScreenConsole.SetForground(ScreenColor.White);
					}
					else if (command.Length != 0 && !Console.AppManager.ExecuteReport(command, text => Write(session, text)))
						Write(session, "Unknown command\n");
					length = 0;
					Write(session, "> ");
				}
				else if (!consumed && c == '\b' && length > 0)
				{
					length--;
					Write(session, "\b \b");
				}
				else if (!consumed && c >= ' ' && length < input.Length)
				{
					input[length++] = c;
					if (!session.Write(c))
						Debug.WriteLineM1("W", "nova", "terminal.control_sequence.unsupported");
				}
			}

			if (mouse is Mosa.DeviceDriver.VirtIO.Devices.VirtIOInputMouse virtioMouse)
				virtioMouse.Poll();
			if (mouse != null)
			{
				var x = (int)Math.Min(mouse.X, (uint)(display.Width - 1));
				var y = (int)Math.Min(mouse.Y, (uint)(display.Height - 1));
				var down = mouse.State == MouseState.Left;
				activity |= down != held || x != lastMouseX || y != lastMouseY;
				if (down && !held)
				{
					var hit = compositor.HitTest(x, y);
					var managedHit = manager.TryHitTest(x, y, out var target, out _, out _, out _);
					var taskbarTarget = hit == taskbar.SurfaceWindow ? taskbar.HitWindow(x - taskbar.SurfaceWindow.X, y - taskbar.SurfaceWindow.Y) : null;
					if (hit == taskbar.SurfaceWindow && taskbar.IsStartButton(x - taskbar.SurfaceWindow.X, y - taskbar.SurfaceWindow.Y))
						menu.SetVisible(!menu.Visible);
					else if (hit == menu.SurfaceWindow)
					{
						var selected = menu.HitTest(x - menu.SurfaceWindow.X, y - menu.SurfaceWindow.Y);
						menu.SetVisible(false);
						if (selected >= 0 && selected <= 5)
						{
							if (selected == 0)
								tools.OpenPerformanceMonitor();
							else if (selected == 1)
								tools.OpenMemoryMonitor();
							else if (selected == 2)
								tools.OpenThreadsMonitor();
							else if (selected == 3)
								tools.OpenStressTest();
							else if (selected == 4)
								tools.OpenFileExplorer();
							else
								tools.OpenMandelbrot();
							terminals.Defocus();
							active = null;
						}
						else if (selected == 10)
						{
							terminals.Defocus();
							manager.SetVisible(aboutWindow, true);
							taskbar.SetEntryVisible(aboutWindow, true);
							active = about;
						}
						else if (selected == 6 || selected == 8 || selected == 9)
						{
							var opened = selected == 6 ? terminals.OpenTerminal() : selected == 8 ? terminals.OpenBoot() : terminals.OpenSystem();
							if (opened)
								active = null;
							else
							{
								terminals.Defocus();
								manager.SetVisible(terminalWindow, true);
								taskbar.SetEntryVisible(terminalWindow, true);
								RestoreTerminal(manager, terminalWindow);
								active = client;
								Write(session, "\nCannot open another window: taskbar is full.\n> ");
							}
						}
						else if (selected == 7)
						{
							terminals.Defocus();
							manager.SetVisible(terminalWindow, true);
							taskbar.SetEntryVisible(terminalWindow, true);
							RestoreTerminal(manager, terminalWindow);
							active = client;
						}
						Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, active);
					}
					else if (tools.MouseDown(taskbarTarget ?? target, hit, x, y))
					{
						menu.SetVisible(false);
						terminals.Defocus();
						active = null;
						Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, null);
					}
					else if (terminals.MouseDown(x, y, taskbarTarget))
					{
						if (menu.Visible)
							menu.SetVisible(false);
						active = null;
						Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, null);
					}
					else
					{
						if (menu.Visible)
							menu.SetVisible(false);
						terminals.Defocus();
						if (taskbarTarget == terminalWindow)
						{
							RestoreTerminal(manager, terminalWindow);
							active = client;
						}
						else if (taskbarTarget == aboutWindow)
							active = about;
						else if (managedHit && target == terminalWindow)
							active = client;
						else if (managedHit && target == aboutWindow)
							active = about;
						else
							hit = null;
						if (hit != null)
						{
							var titleHit = hit == title
								? WindowTitleBar.HitTest(terminalWindow, WindowControls.Close | WindowControls.Minimize | WindowControls.Maximize, x - title.X, y - title.Y)
								: hit == aboutTitle
									? WindowTitleBar.HitTest(aboutWindow, WindowControls.Close, x - aboutTitle.X, y - aboutTitle.Y)
									: WindowTitleHit.None;
							if (titleHit == WindowTitleHit.Close)
							{
								var closing = hit == title ? terminalWindow : aboutWindow;
								manager.SetVisible(closing, false);
								taskbar.SetEntryVisible(closing, false);
								active = closing == terminalWindow ? (about.Visible ? about : null) : (client.Visible ? client : null);
							}
							else if (titleHit == WindowTitleHit.Maximize)
							{
								if (!maximized)
								{
									restoreX = title.X;
									restoreY = title.Y;
									restoreColumns = columns;
									restoreRows = rows;
									SetTerminalSize(manager, glyphs, session, terminalWindow,
										(display.Width - ConsoleScrollbar.Width) / 8, (display.Height - TitleHeight - DockHeight) / 16,
										ref columns, ref rows, ref snapshot, ref renderer);
									manager.Move(terminalWindow, 0, 0);
									maximized = true;
								}
								else
								{
									SetTerminalSize(manager, glyphs, session, terminalWindow,
										restoreColumns, restoreRows, ref columns, ref rows, ref snapshot, ref renderer);
									manager.Move(terminalWindow, restoreX, restoreY);
									maximized = false;
								}
							}
							else if (titleHit == WindowTitleHit.Minimize)
							{
								manager.Minimize(terminalWindow);
								active = about.Visible ? about : null;
							}
							else if (titleHit == WindowTitleHit.Title)
							{
								if (hit != title || !maximized)
								{
									dragTitle = hit;
									dragClient = active;
									dragX = x - hit.X;
									dragY = y - hit.Y;
								}
							}
							else if (!maximized && hit == client && WindowSizing.Hit(client, x, y) != ResizeEdges.None)
							{
								resizing = WindowSizing.Hit(client, x, y);
								manager.ConstrainToDesktop(terminalWindow, display.Width, taskbar.SurfaceWindow.Y);
							}
							else if (hit == about && WindowSizing.Hit(about, x, y) != ResizeEdges.None)
							{
								resizingAbout = WindowSizing.Hit(about, x, y);
								manager.ConstrainToDesktop(aboutWindow, display.Width, taskbar.SurfaceWindow.Y);
							}
							else if (hit == client)
								scrollbar.MouseDown(session, snapshot, client.Client, x - client.X, y - client.Y);
							Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, active);
						}
					}
					tools.RedrawTitles();
				}
				if (!down || x != lastMouseX || y != lastMouseY)
				{
					tools.MouseMove(x, y, down);
					terminals.MouseMove(x, y, down);
					scrollbar.MouseMove(session, snapshot, client.Client, y - client.Y, down);
				}
				if (!down)
				{
					dragTitle = null;
					resizing = ResizeEdges.None;
					resizingAbout = ResizeEdges.None;
				}
				if (resizingAbout != ResizeEdges.None && (x != lastMouseX || y != lastMouseY))
				{
					var width = (resizingAbout & ResizeEdges.Right) != 0 ? WindowSizing.Width(about, x, display.Width, 192) : about.Client.Width;
					var height = (resizingAbout & ResizeEdges.Bottom) != 0 ? WindowSizing.Height(about, y, taskbar.SurfaceWindow.Y, 64) : about.Client.Height;
					if (width != about.Client.Width || height != about.Client.Height)
					{
						manager.Resize(aboutWindow, width, height);
						DrawAbout(about, glyphs);
						Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, active);
					}
				}
				if (dragTitle != null && (x != lastMouseX || y != lastMouseY))
				{
					manager.Move(dragClient == client ? terminalWindow : aboutWindow, x - dragX, y - dragY);
				}
				if (resizing != ResizeEdges.None && (x != lastMouseX || y != lastMouseY))
				{
					var newColumns = (resizing & ResizeEdges.Right) != 0 ? (WindowSizing.Width(client, x, display.Width, 96) - ConsoleScrollbar.Width) / 8 : columns;
					var newRows = (resizing & ResizeEdges.Bottom) != 0 ? WindowSizing.Height(client, y, taskbar.SurfaceWindow.Y, 48) / 16 : rows;
					if (newColumns != columns || newRows != rows)
					{
						SetTerminalSize(manager, glyphs, session, terminalWindow, newColumns, newRows,
							ref columns, ref rows, ref snapshot, ref renderer);
						Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, active);
					}
				}
				var shape = ResizeEdges.None;
				if (down)
					shape = resizing | resizingAbout | tools.ResizeCursor | terminals.ResizeCursor;
				else
				{
					var hover = compositor.HitTest(x, y);
					if (hover == client && !maximized || hover == about)
						shape = WindowSizing.Hit(hover, x, y);
					else
						shape = tools.HitResize(hover, x, y) | terminals.HitResize(hover, x, y);
				}
				if (shape != cursorShape)
				{
					var image = shape == ResizeEdges.Right ? resizeHorizontal : shape == ResizeEdges.Bottom ? resizeVertical
						: shape == ResizeEdges.Corner ? resizeDiagonal : pointer;
					cursor.Client.Fill(0, 0, cursor.Client.Width, cursor.Client.Height, 0);
					cursor.Client.Blit(image, 0, 0, 0, 0, image.Width, image.Height);
					compositor.InvalidateClient(cursor, new Rectangle(0, 0, cursor.Client.Width, cursor.Client.Height));
					cursorShape = shape;
				}
				var hotspotX = shape == ResizeEdges.None ? 0 : 8;
				var hotspotY = shape == ResizeEdges.None ? 0 : 12;
				if (cursor.X != x - hotspotX || cursor.Y != y - hotspotY)
					compositor.Move(cursor, x - hotspotX, y - hotspotY);
				held = down;
				lastMouseX = x;
				lastMouseY = y;
			}

			tools.UpdateStressCycle();
			var now = frequency != 0 ? Platform.ReadPerformanceCounter() : 0;
			var rtcAvailable = Platform.TryGetTime(out var rtcSample);
			var sampleTime = rtcAvailable ? rtcSample : time;
			if (TaskManagerMetrics.IsDesktopRefreshDue(hasTime, rtcAvailable, time.Second, sampleTime.Second,
				frequency, (now - lastSample) & counterMask))
			{
				lastSample = now;
				hasTime = rtcAvailable;
				if (rtcAvailable)
					time = rtcSample;
				taskbar.SetClock(hasTime ? time.Hour : 0, hasTime ? time.Minute : 0);
				var oldWidth = display.Width;
				var oldHeight = display.Height;
				if (display is GraphicsDeviceDisplay gpu && gpu.TryResize())
				{
					ReportStatus(SystemConsoleLog.ResizeMessage(oldWidth, oldHeight, display.Width, display.Height));
					resizePending = true;
					dragTitle = null;
					resizing = ResizeEdges.None;
					resizingAbout = ResizeEdges.None;
					var workHeight = display.Height - DockHeight;
					var previousWallpaper = compositor.Background;
					compositor.ResizeDisplay();
					if (bitmap != null)
						bitmap.DrawTo(compositor.Background);
					else if (proceduralWallpaper)
						WallpaperPresentation.Scale(previousWallpaper, compositor.Background);
					else
						Backgrounds.FillLinear(compositor.Background, 0xFF001838, 0xFF004868, true);
					if (proceduralWallpaper)
					{
						wallpaperNeeded = true;
						showWallpaperStages = !wallpaperReady;
					}
					compositor.Resize(taskbar.SurfaceWindow, display.Width, DockHeight);
					compositor.Move(taskbar.SurfaceWindow, 0, workHeight);
					compositor.Move(menu.SurfaceWindow, 0, workHeight - MenuHeight);
					var maxColumns = (display.Width - ConsoleScrollbar.Width) / 8;
					var maxRows = (workHeight - TitleHeight) / 16;
					if (maximized || columns > maxColumns || rows > maxRows)
						SetTerminalSize(manager, glyphs, session, terminalWindow,
							maximized ? maxColumns : Math.Min(columns, maxColumns), maximized ? maxRows : Math.Min(rows, maxRows),
							ref columns, ref rows, ref snapshot, ref renderer);
					if (maximized)
					{
						restoreColumns = Math.Min(restoreColumns, maxColumns);
						restoreRows = Math.Min(restoreRows, maxRows);
						restoreX = Math.Max(0, Math.Min(restoreX, display.Width - restoreColumns * 8 - ConsoleScrollbar.Width));
						restoreY = Math.Max(0, Math.Min(restoreY, workHeight - TitleHeight - restoreRows * 16));
					}
					manager.ConstrainToDesktop(terminalWindow, display.Width, workHeight);
					if (about.Client.Width > display.Width || about.Client.Height > workHeight - TitleHeight)
					{
						manager.Resize(aboutWindow, Math.Min(about.Client.Width, display.Width), Math.Min(about.Client.Height, workHeight - TitleHeight));
						DrawAbout(about, glyphs);
					}
					manager.ConstrainToDesktop(aboutWindow, display.Width, workHeight);
					terminals.ResizeDesktop(display.Width, display.Height);
					tools.Resize();
					if (proceduralWallpaper)
					{
						ArrangeInitialWindows(manager, tools.PerformanceWindow, wallpaperWindow, display.Width, workHeight);
						DrawWallpaperProgress(wallpaperWindow, glyphs, 0);
						displayedProgress = 0;
						manager.SetVisible(wallpaperWindow, true);
						tools.RefreshTasks();
						tools.RedrawTitles();
					}
					Focus(manager, compositor, glyphs, terminalWindow, aboutWindow, taskbar, null);
					if (mouse != null)
						mouse.SetScreenResolution((uint)display.Width, (uint)display.Height);
					lastMouseX = Math.Min(lastMouseX, display.Width - 1);
					lastMouseY = Math.Min(lastMouseY, display.Height - 1);
					compositor.Move(cursor, lastMouseX - (cursorShape == ResizeEdges.None ? 0 : 8), lastMouseY - (cursorShape == ResizeEdges.None ? 0 : 12));
					firstFrame = true;
					Debug.WriteLineM1("I", "nova", "display.resized", "width", (ulong)display.Width, "height", (ulong)display.Height);
				}
				tools.RefreshTasks();
			}
			if (blinkInterval != 0 && blinkInterval <= counterMask)
			{
				if (((now - lastBlink) & counterMask) >= blinkInterval)
				{
					cursorVisible = !cursorVisible;
					lastBlink = now;
				}
			}
			if (firstFrame || frameInterval == 0 || frameInterval > counterMask
				|| ((now - lastFrame) & counterMask) >= frameInterval)
			{
				if (client.Visible && !compositor.IsFullyOccluded(client))
				{
					session.Capture(snapshot);
					var changed = renderer.Render(snapshot, client.Client, active == client && cursorVisible);
					if (!changed.IsEmpty)
						compositor.InvalidateClient(client, changed);
					var scrollDamage = scrollbar.Draw(snapshot, client.Client);
					if (!maximized)
						WindowSizing.Draw(client.Client);
					if (!scrollDamage.IsEmpty)
						compositor.InvalidateClient(client, scrollDamage);
				}
				if (startupTrace && !desktopPresented) ShowProgress(display, "Rendering terminals...", 3);
				terminals.Render(cursorVisible);
				if (startupTrace && !desktopPresented) ShowProgress(display, "Presenting first frame...", 3);
				compositor.Render();
				if (!desktopPresented)
				{
					desktopPresented = true;
					ReportStatus("Desktop first frame presented.");
					Debug.WriteLineM1("I", "nova", "desktop.frame.presented");
					if (!proceduralWallpaper)
						ReportStatus("Wallpaper ready.");
					Debug.WriteLine("##PASS##");
				}
				if (resizePending)
				{
					resizePending = false;
					ReportStatus("Display resize complete; frame presented.");
				}
				if (firstFrame && proceduralWallpaper && !wallpaperWorkerStarted)
				{
					Debug.WriteLineM1("I", "nova", "wallpaper.renderer.starting");
					WallpaperWorker.Start();
					wallpaperWorkerStarted = true;
				}
				firstFrame = false;
				lastFrame = now;
			}
			HAL.Yield();
			if (!activity)
				Scheduler.IdleForStatistics();
		}
	}

	private static void ArrangeStartupMonitors(WindowManager manager, DesktopTools tools, ManagedWindow progress, int width, int workHeight)
	{
		DesktopStartupLayout.ArrangeMonitors(width, workHeight, TitleHeight, progress != null,
			out var threadsBounds, out var memoryBounds, out var cpuBounds, out var progressBounds);
		PlaceStartupWindow(manager, tools.ThreadsWindow, threadsBounds);
		PlaceStartupWindow(manager, tools.MemoryWindow, memoryBounds);
		PlaceStartupWindow(manager, tools.PerformanceWindow, cpuBounds);
		if (progress != null)
			PlaceStartupWindow(manager, progress, progressBounds);
	}

	private static void PlaceStartupWindow(WindowManager manager, ManagedWindow window, Rectangle bounds)
	{
		var clientHeight = bounds.Height - TitleHeight;
		if (window.Client.Client.Width != bounds.Width || window.Client.Client.Height != clientHeight)
			manager.Resize(window, bounds.Width, clientHeight);
		manager.Move(window, bounds.X, bounds.Y);
	}

	private static void ArrangeInitialWindows(WindowManager manager, ManagedWindow tasks, ManagedWindow progress, int width, int workHeight)
	{
		DesktopStartupLayout.Arrange(width, workHeight, TitleHeight, tasks.Client.Client.Width, tasks.Client.Client.Height,
			progress != null, out var taskBounds, out var progressBounds);
		var taskHeight = taskBounds.Height - TitleHeight;
		if (taskBounds.Width != tasks.Client.Client.Width || taskHeight != tasks.Client.Client.Height)
			manager.Resize(tasks, taskBounds.Width, taskHeight);
		manager.Move(tasks, taskBounds.X, taskBounds.Y);
		if (progress == null)
			return;
		if (progress.Client.Client.Width != progressBounds.Width)
			manager.Resize(progress, progressBounds.Width, DesktopStartupLayout.ProgressHeight);
		manager.Move(progress, progressBounds.X, progressBounds.Y);
		Debug.WriteLineM1("D", "nova", "windows.initial_layout", "tasks", (ulong)taskBounds.Width, "wallpaper", (ulong)progressBounds.Width);
	}

	private static void DrawWallpaperProgress(ManagedWindow progress, GlyphCache glyphs, int completed)
	{
		WindowTitleBar.Draw(progress, glyphs, "Generating background", WindowControls.None);
		var surface = progress.Client.Client;
		surface.Fill(0, 0, surface.Width, surface.Height, 0xFF101820);
		DrawText(surface, glyphs, 8, 4, completed < 10 ? "Preparing wallpaper..." : "Generating wallpaper...", 0xFFFFFFFF);
		var barWidth = surface.Width - 56;
		surface.Fill(8, 28, barWidth, 12, 0xFF26394D);
		surface.Fill(10, 30, (barWidth - 4) * completed / MosaWallpaperRenderer.ProgressSteps, 8, 0xFF35D06F);
		var percent = completed * 100 / MosaWallpaperRenderer.ProgressSteps;
		DrawText(surface, glyphs, surface.Width - 40, 26, percent + "%", 0xFFFFFFFF);
	}

	private static void RenderWallpaper(Surface background)
	{
		var timed = Platform.TryGetUptime(out var started);
		MosaWallpaperRenderer.Render(background);
		var duration = Platform.TryGetUptime(out var finished) && timed && finished >= started ? (ulong?)(finished - started) : null;
		ReportStatus(SystemConsoleLog.WallpaperReadyMessage(duration));
	}

	private static void ShowWallpaper(IDisplay display, Compositor compositor, NovaBitmap bitmap, bool proceduralWallpaper)
	{
		compositor.Invalidate(new Rectangle(0, 0, display.Width, display.Height));
		compositor.Render();
		Debug.WriteLineM1("I", "nova", "wallpaper_only.started");
		var frequency = Platform.GetPerformanceCounterFrequency();
		var counterMask = Platform.GetPerformanceCounterMask();
		var lastSample = frequency != 0 ? Platform.ReadPerformanceCounter() : 0;
		for (;;)
		{
			var now = frequency != 0 ? Platform.ReadPerformanceCounter() : 0;
			if (frequency != 0 && ((now - lastSample) & counterMask) >= frequency)
			{
				lastSample = now;
				if (display is GraphicsDeviceDisplay gpu && gpu.TryResize())
				{
					compositor.ResizeDisplay();
					if (bitmap != null)
						bitmap.DrawTo(compositor.Background);
					else
						WallpaperPresentation.FillStartup(compositor.Background);
					compositor.Render();
					if (proceduralWallpaper)
					{
						RenderWallpaper(compositor.Background);
						compositor.Invalidate(new Rectangle(0, 0, display.Width, display.Height));
						compositor.Render();
					}
					Debug.WriteLineM1("I", "nova", "display.resized", "width", (ulong)display.Width, "height", (ulong)display.Height);
				}
			}
			HAL.Yield();
			Scheduler.IdleForStatistics();
		}
	}

	private static void DrawAbout(Window about, GlyphCache glyphs)
	{
		about.Client.Fill(0, 0, about.Client.Width, about.Client.Height, 0xFF18283C);
		DrawText(about.Client, glyphs, 8, 8, "MOSA Nova", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 28, "Copyright (c) 2008-2026 MOSA Project", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 48, "Contributors:", 0xFF80C8FF);
		DrawText(about.Client, glyphs, 8, 64, "Phil Garcia", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 80, "Simon Wollwage", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 96, "Stefan Andres Charsley", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 112, "Sebastian Loncar", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 128, "Michael Frohlich", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 144, "ShiningLea", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 160, "robot9706", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 176, "kiootic", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 192, "Kai P. Reisert", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 208, "Andrey Turkin", 0xFFFFFFFF);
		DrawText(about.Client, glyphs, 8, 228, "and all MOSA contributors", 0xFFFFFFFF);
		WindowSizing.Draw(about.Client);
	}

	private static IGraphicsDevice FindVirtioDisplay()
	{
		var service = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>();
		if (service == null)
			return null;
		foreach (var candidate in service.GetDevices<IGraphicsDevice>(DeviceStatus.Online))
			if (candidate.Name == "VIRTIO_GPU")
				return candidate.DeviceDriver as IGraphicsDevice;
		return null;
	}

	private static void SetTerminalSize(WindowManager manager, GlyphCache glyphs, ConsoleSession session,
		ManagedWindow window, int newColumns, int newRows, ref int columns, ref int rows,
		ref ConsoleSnapshot snapshot, ref ConsoleRenderer renderer)
	{
		session.Resize(newColumns, newRows, 1024);
		manager.Resize(window, newColumns * 8 + ConsoleScrollbar.Width, newRows * 16);
		columns = newColumns;
		rows = newRows;
		snapshot = new ConsoleSnapshot(columns, rows);
		renderer = new ConsoleRenderer(columns, rows, glyphs);
	}

	private static void RestoreTerminal(WindowManager manager, ManagedWindow window)
	{
		if (!window.Client.IsMinimized)
			return;
		manager.Restore(window);
	}

	private static void Write(ConsoleSession session, string text)
	{
		if (!session.Write(text))
			Debug.WriteLineM1("W", "nova", "terminal.control_sequence.unsupported");
	}

	private static void Benchmark(ConsoleSession output, ConsoleSnapshot dimensions,
		Compositor compositor, Window client, IDisplay display, GlyphCache glyphs, ulong counterMask)
	{
		var session = new ConsoleSession(dimensions.Columns, dimensions.VisibleRows, 1024, 0xFFFFFFFF, 0xFF101820);
		var snapshot = new ConsoleSnapshot(dimensions.Columns, dimensions.VisibleRows);
		var renderer = new ConsoleRenderer(dimensions.Columns, dimensions.VisibleRows, glyphs);
		var target = new Surface(client.Client.Width, client.Client.Height, client.Client.Width);
		var frequency = Platform.GetPerformanceCounterFrequency();
		Debug.WriteLineM1("I", "nova", "benchmark.clock", "frequency_hz", frequency);
		if (frequency == 0)
		{
			Write(output, "Benchmark unavailable: performance counter has no frequency.\n");
			return;
		}
		var counts = new[] { 100, 1000, 10000, 100000 };
		var results = new[]
		{
			new BenchmarkResult("Text write: 100 lines"),
			new BenchmarkResult("Text write: 1000 lines"),
			new BenchmarkResult("Text write: 10000 lines"),
			new BenchmarkResult("Text write: 100000 lines"),
			new BenchmarkResult("Off-screen text draw: one frame"),
			new BenchmarkResult("Progress-frame display: one frame"),
			new BenchmarkResult("Incremental scroll: 100 lines"),
			new BenchmarkResult("Full redraw scroll: 100 lines")
		};
		for (var run = 0; run < counts.Length * 3; run++)
		{
			var test = run / 3;
			var count = counts[test];
			session.Clear();
			renderer.Invalidate();
			var glyphCount = renderer.GlyphsRasterized;
			var copied = renderer.PixelsCopied;
			var frames = compositor.FramesPresented;
			var regions = compositor.RegionsPresented;
			var pixels = compositor.PixelsPresented;
			var graphicsDisplay = display as GraphicsDeviceDisplay;
			var transferred = graphicsDisplay == null ? 0UL : graphicsDisplay.PixelsTransferred;
			var start = Platform.ReadPerformanceCounter();
			var lastSample = start;
			ulong processTicks = 0;
			for (var i = 0; i < count; i++)
			{
				if (!session.WriteBytes("0123456789 native benchmark line\n"))
					Debug.WriteLineM1("W", "nova", "benchmark.text_rejected");
				if ((i & 255) == 255)
				{
					var sample = Platform.ReadPerformanceCounter();
					processTicks += (sample - lastSample) & counterMask;
					lastSample = sample;
				}
			}
			var processed = Platform.ReadPerformanceCounter();
			processTicks += (processed - lastSample) & counterMask;
			session.Capture(snapshot);
			var changed = renderer.Render(snapshot, target, false);
			var rasterized = Platform.ReadPerformanceCounter();
			if (!changed.IsEmpty)
				compositor.InvalidateClient(client, changed);
			compositor.Render();
			var presented = Platform.ReadPerformanceCounter();
			results[test].Add(processTicks);
			if (test == counts.Length - 1)
			{
				results[4].Add((rasterized - processed) & counterMask);
				results[5].Add((presented - rasterized) & counterMask);
			}
			var frameCount = compositor.FramesPresented - frames;
			var pixelCount = compositor.PixelsPresented - pixels;
			Debug.WriteLineM1("D", "nova", "benchmark.sample", "lines", (ulong)count, "process_ticks", processTicks);
			Debug.WriteLineM1("D", "nova", "benchmark.render", "raster_ticks", (rasterized - processed) & counterMask, "compose_present_ticks", (presented - rasterized) & counterMask);
			Debug.WriteLineM1("D", "nova", "benchmark.frame", "frames", frameCount, "glyphs", renderer.GlyphsRasterized - glyphCount);
			Debug.WriteLineM1("D", "nova", "benchmark.copy", "copied_pixels", renderer.PixelsCopied - copied, "dirty_regions", compositor.RegionsPresented - regions);
			Debug.WriteLineM1("D", "nova", "benchmark.transfer", "framebuffer_bytes", pixelCount * 4, "device_bytes", (graphicsDisplay == null ? pixelCount : graphicsDisplay.PixelsTransferred - transferred) * 4);
		}
		var match = true;
		for (var run = 0; run < 3; run++)
		{
			var same = BenchmarkScrolling(snapshot.Columns, snapshot.VisibleRows, glyphs, counterMask,
				out var incrementalTicks, out var fullTicks);
			match &= same;
			results[6].Add(incrementalTicks);
			results[7].Add(fullTicks);
		}
		Write(output, "Terminal benchmarks: 3 runs per named test\n");
		Write(output, "Best = fastest; Avg = mean; Worst = slowest.\n");
		for (var test = 0; test < results.Length; test++)
		{
			var result = results[test];
			Write(output, result.Name + "\n" + result.Summary(frequency) + "\n");
			Debug.WriteLineM1("D", "nova", "benchmark.summary", "test", (ulong)test, "samples", (ulong)result.Samples);
			Debug.WriteLineM1("D", "nova", "benchmark.timing", "best_ticks", result.Best, "average_ticks", result.Average);
			Debug.WriteLineM1("D", "nova", "benchmark.timing", "worst_ticks", result.Worst);
		}
		Write(output, match ? "Scroll image comparison: PASS\n" : "Scroll image comparison: FAILED\n");
		BenchmarkGraphics(output, frequency, counterMask);
		Write(output, "Times in milliseconds; lower is better.\n");
		Debug.WriteLineM1("I", "nova", "benchmark.complete");
	}

	private static void BenchmarkGraphics(ConsoleSession output, ulong frequency, ulong counterMask)
	{
		const int samples = 3;
		const int vertexOperations = 250000;
		const int fillIterations = 12;
		const int conversionOperations = 100000;
		var floatMath = new BenchmarkResult("Vertex math: float");
		var fixedMath = new BenchmarkResult("Vertex math: fixed 24.8");
		var rowFill = new BenchmarkResult("Surface.Fill: row spans");
		var scalarFill = new BenchmarkResult("Surface.Fill: scalar baseline");
		var scalarBlend = new BenchmarkResult("Surface.BlendFill: scalar source-over");
		var directRgb = new BenchmarkResult("RGB888 present: direct");
		var scaledRgb = new BenchmarkResult("RGB888 present: per-channel scaling");
		var optimizedSurface = new Surface(320, 200, 320);
		var scalarSurface = new Surface(320, 200, 320);
		var blendSurface = new Surface(320, 1, 320);
		var rgbFormat = new RgbPixelFormat(16, 8, 8, 8, 0, 8);

		for (var sample = 0; sample < samples; sample++)
		{
			var x = 0.5f;
			var y = 0.75f;
			var start = Platform.ReadPerformanceCounter();
			for (var i = 0; i < vertexOperations; i++)
			{
				var coordinate = i & 255;
				x = (3f * x + 2f * y + coordinate) * 0.125f;
				y = (3f * y - x + 0.5f) * 0.25f;
			}
			floatMath.Add((Platform.ReadPerformanceCounter() - start) & counterMask);
			graphicsBenchmarkSink ^= (uint)(x * 256f) ^ (uint)(y * 256f);

			var fixedX = 128;
			var fixedY = 192;
			start = Platform.ReadPerformanceCounter();
			for (var i = 0; i < vertexOperations; i++)
			{
				var coordinate = (i & 255) * 256;
				fixedX = (3 * fixedX + 2 * fixedY + coordinate) / 8;
				fixedY = (3 * fixedY - fixedX + 128) / 4;
			}
			fixedMath.Add((Platform.ReadPerformanceCounter() - start) & counterMask);
			graphicsBenchmarkSink ^= (uint)fixedX ^ (uint)fixedY;

			start = Platform.ReadPerformanceCounter();
			for (var iteration = 0; iteration < fillIterations; iteration++)
				optimizedSurface.Fill(0, 0, optimizedSurface.Width, optimizedSurface.Height, 0xFF234567);
			rowFill.Add((Platform.ReadPerformanceCounter() - start) & counterMask);

			start = Platform.ReadPerformanceCounter();
			for (var iteration = 0; iteration < fillIterations; iteration++)
				for (var row = 0; row < scalarSurface.Height; row++)
					for (var column = 0; column < scalarSurface.Width; column++)
						scalarSurface.SetPixel(column, row, 0xFF234567);
			scalarFill.Add((Platform.ReadPerformanceCounter() - start) & counterMask);

			blendSurface.Fill(0, 0, blendSurface.Width, blendSurface.Height, 0xFF102030);
			start = Platform.ReadPerformanceCounter();
			for (var iteration = 0; iteration < fillIterations * 8; iteration++)
				blendSurface.BlendFill(0, 0, blendSurface.Width, blendSurface.Height, 0x80203040);
			scalarBlend.Add((Platform.ReadPerformanceCounter() - start) & counterMask);

			uint checksum = 0;
			start = Platform.ReadPerformanceCounter();
			for (var i = 0; i < conversionOperations; i++)
				checksum ^= rgbFormat.Convert((uint)i * 2654435761u);
			directRgb.Add((Platform.ReadPerformanceCounter() - start) & counterMask);
			graphicsBenchmarkSink ^= checksum;

			checksum = 0;
			start = Platform.ReadPerformanceCounter();
			for (var i = 0; i < conversionOperations; i++)
			{
				var pixel = (uint)i * 2654435761u;
				checksum ^= (((((pixel >> 16) & 255) * 255 + 127) / 255) << 16)
					| (((((pixel >> 8) & 255) * 255 + 127) / 255) << 8)
					| (((pixel & 255) * 255 + 127) / 255);
			}
			scaledRgb.Add((Platform.ReadPerformanceCounter() - start) & counterMask);
			graphicsBenchmarkSink ^= checksum;
		}

		Write(output, "Graphics microbenchmarks: 3 runs per operation\n");
		Write(output, floatMath.Name + ": " + floatMath.Summary(frequency) + "\n");
		Write(output, fixedMath.Name + ": " + fixedMath.Summary(frequency) + "\n");
		Write(output, rowFill.Name + ": " + rowFill.Summary(frequency) + "\n");
		Write(output, scalarFill.Name + ": " + scalarFill.Summary(frequency) + "\n");
		Write(output, scalarBlend.Name + ": " + scalarBlend.Summary(frequency) + "\n");
		Write(output, directRgb.Name + ": " + directRgb.Summary(frequency) + "\n");
		Write(output, scaledRgb.Name + ": " + scaledRgb.Summary(frequency) + "\n");
		Write(output, "SSE2 blend timing unavailable: MOSA has no packed integer-vector API.\n");
		Debug.WriteLineM1("D", "nova", "benchmark.graphics.sink", "value", graphicsBenchmarkSink);
	}

	private static bool BenchmarkScrolling(int columns, int rows, GlyphCache glyphs, ulong counterMask,
		out ulong incrementalTicks, out ulong fullTicks)
	{
		incrementalTicks = 0;
		fullTicks = 0;
		var incrementalSession = new ConsoleSession(columns, rows, 1024, 0xFFFFFFFF, 0xFF101820);
		var fullSession = new ConsoleSession(columns, rows, 1024, 0xFFFFFFFF, 0xFF101820);
		var incrementalSnapshot = new ConsoleSnapshot(columns, rows);
		var fullSnapshot = new ConsoleSnapshot(columns, rows);
		var incrementalRenderer = new ConsoleRenderer(columns, rows, glyphs);
		var fullRenderer = new ConsoleRenderer(columns, rows, glyphs);
		var incrementalSurface = new Surface(columns * 8, rows * 16, columns * 8);
		var fullSurface = new Surface(columns * 8, rows * 16, columns * 8);
		for (var i = 0; i < rows; i++)
		{
			if (!incrementalSession.WriteBytes("native scroll line\n") || !fullSession.WriteBytes("native scroll line\n"))
			{
				Debug.WriteLineM1("W", "nova", "benchmark.text_rejected");
				return false;
			}
		}
		incrementalSession.Capture(incrementalSnapshot);
		fullSession.Capture(fullSnapshot);
		incrementalRenderer.Render(incrementalSnapshot, incrementalSurface, false);
		fullRenderer.Render(fullSnapshot, fullSurface, false);
		var incrementalGlyphs = incrementalRenderer.GlyphsRasterized;
		var fullGlyphs = fullRenderer.GlyphsRasterized;
		incrementalTicks = RunScrollBenchmark(incrementalSession, incrementalSnapshot, incrementalRenderer,
			incrementalSurface, false, counterMask);
		fullTicks = RunScrollBenchmark(fullSession, fullSnapshot, fullRenderer, fullSurface, true, counterMask);
		var match = true;
		for (var y = 0; y < incrementalSurface.Height && match; y++)
			for (var x = 0; x < incrementalSurface.Width; x++)
				if (incrementalSurface.GetPixel(x, y) != fullSurface.GetPixel(x, y))
				{
					match = false;
					break;
				}
		Debug.WriteLineM1("D", "nova", "benchmark.scroll.timing", "incremental_ticks", incrementalTicks, "full_ticks", fullTicks);
		Debug.WriteLineM1("D", "nova", "benchmark.scroll.glyphs", "incremental", incrementalRenderer.GlyphsRasterized - incrementalGlyphs, "full", fullRenderer.GlyphsRasterized - fullGlyphs);
		Debug.WriteLineM1("D", "nova", "benchmark.scroll.result", "copied_pixels", incrementalRenderer.PixelsCopied, "pixel_match", match ? 1UL : 0UL);
		return match;
	}

	private static ulong RunScrollBenchmark(ConsoleSession session, ConsoleSnapshot snapshot, ConsoleRenderer renderer,
		Surface target, bool fullRedraw, ulong counterMask)
	{
		var previous = Platform.ReadPerformanceCounter();
		ulong ticks = 0;
		for (var i = 0; i < 100; i++)
		{
			if (!session.WriteBytes("native scroll line\n"))
				Debug.WriteLineM1("W", "nova", "benchmark.text_rejected");
			session.Capture(snapshot);
			if (fullRedraw)
				renderer.Invalidate();
			renderer.Render(snapshot, target, false);
			var sample = Platform.ReadPerformanceCounter();
			ticks += (sample - previous) & counterMask;
			previous = sample;
		}
		return ticks;
	}

	private static void Focus(WindowManager manager, Compositor compositor, GlyphCache glyphs,
		ManagedWindow terminalWindow, ManagedWindow aboutWindow, Taskbar taskbar, Window active)
	{
		var title = terminalWindow.TitleBar;
		var client = terminalWindow.Client;
		var aboutTitle = aboutWindow.TitleBar;
		var terminalActive = active == client;
		if (active != null)
			manager.Focus(terminalActive ? terminalWindow : aboutWindow);
		WindowTitleBar.Draw(terminalWindow, glyphs, "Nova Terminal", WindowControls.Close | WindowControls.Minimize | WindowControls.Maximize);
		WindowTitleBar.Draw(aboutWindow, glyphs, "About Nova", WindowControls.Close);
		taskbar.Redraw();
		compositor.InvalidateClient(title, new Rectangle(0, 0, title.Client.Width, title.Client.Height));
		compositor.InvalidateClient(aboutTitle, new Rectangle(0, 0, aboutTitle.Client.Width, aboutTitle.Client.Height));
	}

	private static void DrawText(Surface surface, GlyphCache glyphs, int x, int y, string text, uint color)
	{
		BitmapText.Draw(surface, glyphs, text, x, y, color, new Rectangle(0, 0, surface.Width, surface.Height));
	}
}
