// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Windows;
using Xunit;

namespace Mosa.BareMetal.Nova.Graphical
{
	internal static class WindowsDesktop
	{
		internal const int TitleHeight = 26;

		internal static void TraceStartup(string message)
		{
		}
	}
}

namespace Mosa.BareMetal.Nova.Console
{
	internal static class AppManager
	{
		internal static string ReportCommands => throw new InvalidOperationException("Read-only console requested shell commands.");
		internal static bool ExecuteReport(string command, Action<string> write) => throw new InvalidOperationException("Read-only console executed a shell command.");
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class SystemConsoleTests
	{
		[Theory]
		[InlineData(0UL, "[0.0s] Desktop starting")]
		[InlineData(32UL, "[3.2s] Desktop starting")]
		[InlineData(12345UL, "[1234.5s] Desktop starting")]
		public void TimestampHasOneDecimalAndIsRetained(ulong tenths, string expected)
		{
			var log = new SystemConsoleLog();
			Assert.Equal(expected, log.Write(tenths, "Desktop starting"));
			Assert.StartsWith(expected, Read(log.Session));
		}

		[Theory]
		[InlineData(0UL, "Wallpaper ready; creation time: 0.0s.")]
		[InlineData(32UL, "Wallpaper ready; creation time: 3.2s.")]
		[InlineData(12345UL, "Wallpaper ready; creation time: 1234.5s.")]
		[InlineData(null, "Wallpaper ready; creation time: unavailable.")]
		public void WallpaperCreationDurationHasOneDecimalOrExplicitUnavailable(ulong? tenths, string expected)
		{
			Assert.Equal(expected, SystemConsoleLog.WallpaperReadyMessage(tenths));
		}

		[Fact]
		public void MissingClockIsExplicitAndInvalidMessagesAreRejected()
		{
			var log = new SystemConsoleLog();
			Assert.Equal("[time unavailable] Warning", log.Write(null, "Warning"));
			Assert.Throws<ArgumentNullException>(() => log.Write(0, null));
			Assert.Throws<InvalidOperationException>(() => log.Write(0, "\x1b[1K"));
		}

		[Theory]
		[InlineData(1278, 720, "Display resize: 1280x720 -> 1278x720 (width -2, height +0)")]
		[InlineData(1280, 722, "Display resize: 1280x720 -> 1280x722 (width +0, height +2)")]
		public void ResizeReportsActualSignedPixelDifferences(int width, int height, string expected)
		{
			Assert.Equal(expected, SystemConsoleLog.ResizeMessage(1280, 720, width, height));
		}

		[Theory]
		[InlineData(0x0A00020Fu, "10.0.2.15")]
		[InlineData(0xC0A80101u, "192.168.1.1")]
		[InlineData(0xFFFFFFFFu, "255.255.255.255")]
		public void IPv4AddressUsesDottedDecimal(uint address, string expected)
		{
			Assert.Equal(expected, SystemConsoleLog.FormatIPv4(address));
		}

		[Fact]
		public void HistoryIsBoundedAndKeepsNewestMessages()
		{
			var log = new SystemConsoleLog();
			for (var i = 0; i < 1100; i++)
				log.Write((ulong)i, "Event " + i);
			var snapshot = new ConsoleSnapshot(80, 24);
			log.Session.Capture(snapshot);
			Assert.InRange(snapshot.MaxScrollback, 1, 1000);
			Assert.Contains("Event 1099", Read(log.Session));
			Assert.DoesNotContain("Event 0", Read(log.Session));
		}

		[Fact]
		public void SystemConsoleIsReadOnlyAndRetainsHistoryAcrossCloseAndResize()
		{
			var compositor = new Compositor(new Display());
			var manager = new WindowManager(compositor);
			var glyphs = new GlyphCache(new Glyphs());
			var taskbar = new Taskbar(compositor, glyphs, 0, 448, 640, 32);
			var log = new SystemConsoleLog();
			log.Write(12, "Desktop starting");
			var terminals = new AdditionalTerminals(manager, compositor, taskbar, glyphs, 640, 60, 20, log);
			Assert.True(taskbar.IsStartButton(59, 10));
			var window = taskbar.HitWindow(64, 10);
			Assert.NotNull(window);
			Assert.Equal("System Console", window.Client.Title);
			Assert.False(window.Client.Visible);
			Assert.True(terminals.MouseDown(65, 458, window));
			Assert.True(window.Client.Visible);
			Assert.True(window.Client.IsFocused);
			Assert.Null(taskbar.HitWindow(144, 10));
			var before = Read(log.Session, 60, 20);
			terminals.KeyPressed(new Key { Character = 'x' });
			terminals.KeyPressed(new Key { Character = '\n' });
			Assert.Equal(before, Read(log.Session, 60, 20));
			manager.Minimize(window);
			Assert.True(terminals.MouseDown(65, 458, window));
			Assert.False(window.Client.IsMinimized);
			Assert.True(terminals.MouseDown(window.TitleBar.X + window.TitleBar.Client.Width - 12, window.TitleBar.Y + 13, null));
			Assert.False(window.Client.Visible);
			Assert.Same(window, taskbar.HitWindow(65, 10));
			log.Write(25, "While closed");
			terminals.ResizeDesktop(600, 480);
			Assert.True(terminals.MouseDown(65, 458, window));
			Assert.True(window.Client.Visible);
			Assert.Same(window, taskbar.HitWindow(65, 10));
			Assert.True(terminals.OpenSystem());
			Assert.Null(taskbar.HitWindow(144, 10));
			Assert.Contains("Desktop starting", Read(log.Session, 60, 20));
			Assert.Contains("While closed", Read(log.Session, 60, 20));
			terminals.Render(false);
		}

		[Theory]
		[InlineData(1, true, false)]
		[InlineData(2, false, true)]
		[InlineData(3, true, true)]
		public void SystemConsoleResizesOnlySelectedEdges(int direction, bool changesWidth, bool changesHeight)
		{
			var compositor = new Compositor(new Display());
			var manager = new WindowManager(compositor);
			var taskbar = new Taskbar(compositor, new GlyphCache(new Glyphs()), 0, 448, 640, 32);
			var terminals = new AdditionalTerminals(manager, compositor, taskbar, new GlyphCache(new Glyphs()), 640, 40, 12, new SystemConsoleLog());
			Assert.True(terminals.OpenSystem());
			var window = taskbar.HitWindow(65, 10);
			var client = window.Client;
			var width = client.Client.Width;
			var height = client.Client.Height;
			var x = client.X + ((direction & 1) != 0 ? width - 1 : width / 2);
			var y = client.Y + ((direction & 2) != 0 ? height - 1 : height / 2);
			Assert.Equal((ResizeEdges)direction, terminals.HitResize(client, x, y));
			Assert.True(terminals.MouseDown(x, y, null));
			Assert.Equal((ResizeEdges)direction, terminals.ResizeCursor);
			terminals.MouseMove(x + 40, y + 32, true);
			Assert.Equal(changesWidth, client.Client.Width > width);
			Assert.Equal(changesHeight, client.Client.Height > height);
			terminals.MouseMove(x + 40, y + 32, false);
			Assert.Equal(ResizeEdges.None, terminals.ResizeCursor);
		}

		private static string Read(ConsoleSession session, int columns = 80, int rows = 24)
		{
			var snapshot = new ConsoleSnapshot(columns, rows);
			session.Capture(snapshot);
			var text = "";
			for (var y = 0; y < rows; y++)
			{
				for (var x = 0; x < columns; x++)
					text += snapshot.GetVisibleCell(x, y).Character;
				text += "\n";
			}
			return text;
		}

		private sealed class Glyphs : IGlyphSource
		{
			public byte GetRow(char character, int row) => 0;
		}

		private sealed class Display : IDisplay
		{
			public int Width => 640;
			public int Height => 480;
			public void Present(Surface surface, Rectangle[] regions, int count) { }
		}
	}
}
