// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class TaskbarClockTests
{
	[Theory]
	[InlineData(0, 0, "00:00")]
	[InlineData(9, 5, "09:05")]
	[InlineData(23, 59, "23:59")]
	public void ClockShowsZeroPadded24HourTimeAtRight(int hour, int minute, string expected)
	{
		var compositor = new Compositor(new Display());
		var glyphs = new GlyphCache(new Glyphs());
		var taskbar = new Taskbar(compositor, glyphs, 0, 0, 240, 32);
		taskbar.SetClock(hour, minute);
		var reference = new Surface(240, 32, 240);
		reference.Fill(0, 0, 240, 32, 0xFF111A2D);
		BitmapText.Draw(reference, glyphs, expected, 196, 8, 0xFFF5F9FF, new Rectangle(192, 0, 48, 32));
		for (var y = 8; y < 24; y++)
			for (var x = 192; x < 240; x++)
				Assert.Equal(reference.GetPixel(x, y), taskbar.SurfaceWindow.Client.GetPixel(x, y));
		compositor.Render();
		var frames = compositor.FramesPresented;
		taskbar.SetClock(hour, minute);
		compositor.Render();
		Assert.Equal(frames, compositor.FramesPresented);
		taskbar.SetClock((hour + 1) % 24, minute);
		compositor.Render();
		Assert.Equal(frames + 1, compositor.FramesPresented);
	}

	[Fact]
	public void CpuAndClockReserveSeparateRegionsForCompressedPinnedButtons()
	{
		var compositor = new Compositor(new Display());
		var manager = new WindowManager(compositor);
		var taskbar = new Taskbar(compositor, new GlyphCache(new Glyphs()), 0, 0, 240, 32);
		var normal = manager.Create("Terminal", 0, 0, 2, 2, 1);
		var pinned = manager.Create("Tasks", 0, 0, 2, 2, 1);
		taskbar.Add(normal, "Terminal", 88);
		taskbar.Add(pinned, "Tasks", 48, pinned: true);
		taskbar.SetCpuUsage(50);
		taskbar.SetClock(12, 30);
		Assert.Same(normal, taskbar.HitWindow(64, 10));
		Assert.Same(pinned, taskbar.HitWindow(104, 10));
		Assert.Null(taskbar.HitWindow(144, 10));
		Assert.Null(taskbar.HitWindow(192, 10));
		Assert.Equal(0xFF52647Au, taskbar.SurfaceWindow.Client.GetPixel(147, 4));
		compositor.Resize(taskbar.SurfaceWindow, 100, 32);
		taskbar.Redraw();
		Assert.Same(normal, taskbar.HitWindow(64, 10));
		Assert.Same(pinned, taskbar.HitWindow(65, 10));
		Assert.Null(taskbar.HitWindow(66, 10));
	}

	[Theory]
	[InlineData(-1, 0)]
	[InlineData(24, 0)]
	[InlineData(0, -1)]
	[InlineData(0, 60)]
	public void InvalidTimeIsRejected(int hour, int minute)
	{
		var taskbar = new Taskbar(new Compositor(new Display()), new GlyphCache(new Glyphs()), 0, 0, 240, 32);
		Assert.Throws<ArgumentOutOfRangeException>(() => taskbar.SetClock(hour, minute));
	}

	private sealed class Glyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => (byte)character;
	}

	private sealed class Display : IDisplay
	{
		public int Width => 240;
		public int Height => 32;
		public void Present(Surface surface, Rectangle[] regions, int count) { }
	}
}
