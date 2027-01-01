// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsCompositorTests
{
	private sealed class SolidGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0xFF;
	}

	private sealed class CharacterGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => row == 0 ? (byte)character : (byte)0;
	}

	private sealed class FakeDisplay : IDisplay
	{
		public int Width => 6;
		public int Height => 4;
		public readonly Surface Frame = new(6, 4, 6);
		public int PresentCount;
		public int RegionCount;

		public void Present(Surface surface, Rectangle[] regions, int count)
		{
			for (var i = 0; i < count; i++)
			{
				var region = regions[i];
				Frame.Blit(surface, region.X, region.Y, region.X, region.Y, region.Width, region.Height);
			}
			PresentCount++;
			RegionCount = count;
		}
	}

	private sealed class WideDisplay : IDisplay
	{
		public int Width => 240;
		public int Height => 30;
		public Surface Frame { get; } = new Surface(240, 30, 240);
		public void Present(Surface surface, Rectangle[] regions, int count)
		{
			for (var i = 0; i < count; i++)
			{
				var region = regions[i];
				Frame.Blit(surface, region.X, region.Y, region.X, region.Y, region.Width, region.Height);
			}
		}
	}

	private sealed class DamageDisplay : IDisplay
	{
		public int Width { get; set; } = 100;
		public int Height { get; set; } = 100;
		public int Count;
		public Rectangle Region;

		public void Present(Surface surface, Rectangle[] regions, int count)
		{
			Count = count;
			Region = regions[0];
		}
	}

	[Fact]
	public void DisplayResizeReplacesDamageAndPreservesFocusedWindow()
	{
		var display = new DamageDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		var window = manager.Create("tool", 70, 60, 20, 24, 26, true);
		manager.Focus(window);
		display.Width = 64;
		display.Height = 80;
		compositor.ResizeDisplay();
		manager.ConstrainToDesktop(window, 64, 60);
		compositor.Render();
		Assert.Equal(64, compositor.Background.Width);
		Assert.Equal(80, compositor.Background.Height);
		Assert.Equal(1, display.Count);
		Assert.Equal(new Rectangle(0, 0, 64, 80), display.Region);
		Assert.Equal(44, window.TitleBar.X);
		Assert.Equal(10, window.TitleBar.Y);
		Assert.Same(window.Client, compositor.FocusedWindow);
		Assert.Same(window.Client, compositor.HitTest(52, 50));
		display.Width = 180;
		compositor.ResizeDisplay();
		compositor.Render();
		Assert.Equal(new Rectangle(0, 0, 180, 80), display.Region);
	}

	[Fact]
	public void MovingAndRaisingWindowsRecomposesOverlaps()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 6, 4, 0xFF0000FF);
		var first = new Window("first", 0, 0, 4, 3);
		var second = new Window("second", 2, 0, 4, 3);
		first.Client.Fill(0, 0, 4, 3, 0xFFFF0000);
		second.Client.Fill(0, 0, 4, 3, 0xFF00FF00);
		compositor.Add(first);
		compositor.Add(second);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(2, 1));

		compositor.Raise(first);
		compositor.Render();
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(2, 1));

		compositor.Move(first, -2, 1);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(2, 1));
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(0, 1));
		Assert.Equal(0xFF0000FFu, display.Frame.GetPixel(0, 0));
	}

	[Fact]
	public void PartialDamageRecompositesTranslucentWindowsAboveChangedContent()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		var lower = new Window("lower", 0, 0, 3, 3);
		var upper = new Window("upper", 1, 0, 2, 3);
		lower.Client.Fill(0, 0, 3, 3, 0xFFFF0000);
		upper.Client.Fill(0, 0, 2, 3, 0x80008000);
		compositor.Add(lower);
		compositor.Add(upper);
		compositor.Render();
		Assert.Equal(0xFF7F8000u, display.Frame.GetPixel(1, 1));
		lower.Client.SetPixel(1, 1, 0xFF0000FF);
		compositor.InvalidateClient(lower, new Rectangle(1, 1, 1, 1));
		compositor.Render();
		Assert.Equal(0xFF00807Fu, display.Frame.GetPixel(1, 1));
		Assert.Equal(0xFF7F8000u, display.Frame.GetPixel(2, 1));
	}

	[Fact]
	public void InvalidationCoalescesAndIdleDoesNotPresent()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		compositor.Render();
		display.PresentCount = 0;
		compositor.Invalidate(new Rectangle(0, 0, 1, 1));
		compositor.Invalidate(new Rectangle(1, 0, 1, 1));
		compositor.Render();
		compositor.Render();
		Assert.Equal(1, display.PresentCount);
	}

	[Fact]
	public void ExcessiveDisjointDamageFallsBackToOneFullFrame()
	{
		var display = new DamageDisplay();
		var compositor = new Compositor(display);
		compositor.Render();
		for (var i = 0; i < 33; i++)
			compositor.Invalidate(new Rectangle((i % 9) * 3, (i / 9) * 3, 1, 1));
		compositor.Render();
		Assert.Equal(1, display.Count);
		Assert.Equal(0, display.Region.X);
		Assert.Equal(0, display.Region.Y);
		Assert.Equal(100, display.Region.Width);
		Assert.Equal(100, display.Region.Height);
	}

	[Fact]
	public void DisjointDamageIsPresentedAsOneCompletedFrame()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		compositor.Render();
		display.PresentCount = 0;
		compositor.Invalidate(new Rectangle(0, 0, 1, 1));
		compositor.Invalidate(new Rectangle(5, 3, 1, 1));
		compositor.Render();
		Assert.Equal(1, display.PresentCount);
		Assert.Equal(2, display.RegionCount);
		Assert.Equal(2ul, compositor.FramesPresented);
		Assert.Equal(3ul, compositor.RegionsPresented);
		Assert.Equal(26ul, compositor.PixelsPresented);
	}

	[Fact]
	public void ResizingPreservesContentAndRestoresExposedBackground()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 6, 4, 0xFF0000FF);
		var window = new Window("window", 0, 0, 4, 3);
		window.Client.Fill(0, 0, 4, 3, 0xFFFF0000);
		compositor.Add(window);
		compositor.Render();
		compositor.Resize(window, 2, 2);
		compositor.Render();
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(1, 1));
		Assert.Equal(0xFF0000FFu, display.Frame.GetPixel(3, 1));
		Assert.Equal(0xFFFF0000u, window.Client.GetPixel(1, 1));
	}

	[Fact]
	public void HiddenWindowUpdatesAppearWhenShown()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		var window = new Window("window", 1, 1, 2, 2);
		compositor.Add(window);
		compositor.Render();
		compositor.SetVisible(window, false);
		compositor.Render();
		window.Client.Fill(0, 0, 2, 2, 0xFF00FF00);
		display.PresentCount = 0;
		compositor.InvalidateClient(window, new Rectangle(0, 0, 2, 2));
		compositor.Render();
		Assert.Equal(0, display.PresentCount);
		compositor.SetVisible(window, true);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(1, 1));
	}

	[Fact]
	public void OcclusionRequiresAnOpaqueCoverOfTheVisibleRegion()
	{
		var compositor = new Compositor(new FakeDisplay());
		var window = new Window("window", -1, 0, 4, 3);
		var cover = new Window("cover", 0, 0, 3, 3);
		compositor.Add(window);
		compositor.Add(cover);
		Assert.False(compositor.IsFullyOccluded(window));
		cover.Client.Fill(0, 0, 3, 3, 0xFF000000);
		Assert.True(compositor.IsFullyOccluded(window));
		cover.Client.SetPixel(1, 1, 0x80000000);
		Assert.False(compositor.IsFullyOccluded(window));
		cover.Client.Fill(0, 0, 3, 3, 0xFFFFFFFF);
		compositor.Move(cover, 1, 0);
		Assert.False(compositor.IsFullyOccluded(window));
		compositor.SetVisible(window, false);
		Assert.True(compositor.IsFullyOccluded(window));
	}

	[Fact]
	public void RectangleClippingHandlesExtremeCoordinates()
	{
		var screen = new Rectangle(0, 0, 6, 4);
		Assert.True(screen.Intersect(new Rectangle(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue)).IsEmpty);
		Assert.True(screen.Intersect(new Rectangle(int.MinValue, 0, int.MaxValue, 2)).IsEmpty);
		var intersection = screen.Intersect(new Rectangle(-3, -2, 5, 5));
		Assert.Equal(2, intersection.Width);
		Assert.Equal(3, intersection.Height);
	}

	[Fact]
	public void FocusMinimizeAndMaximizeMaintainWindowState()
	{
		var compositor = new Compositor(new FakeDisplay());
		var first = new Window("first", 1, 1, 2, 2);
		var second = new Window("second", 0, 0, 2, 2);
		compositor.Add(first);
		compositor.Add(second);
		Assert.Same(second, compositor.HitTest(1, 1));
		compositor.Focus(first);
		Assert.Same(first, compositor.FocusedWindow);
		Assert.True(first.IsFocused);
		Assert.Same(first, compositor.HitTest(1, 1));
		compositor.Maximize(first, new Rectangle(0, 0, 6, 3));
		Assert.True(first.IsMaximized);
		Assert.Equal(6, first.Client.Width);
		compositor.Minimize(first);
		Assert.Null(compositor.FocusedWindow);
		Assert.False(first.Visible);
		Assert.Same(second, compositor.HitTest(1, 1));
		compositor.Restore(first);
		Assert.True(first.Visible);
		Assert.True(first.IsMaximized);
		compositor.Restore(first);
		Assert.False(first.IsMaximized);
		Assert.Equal(1, first.X);
		Assert.Equal(2, first.Client.Width);
	}

	[Fact]
	public void RaisingNormalWindowsDoesNotCoverOverlaysOrCursor()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		var overlay = new Window("overlay", 0, 0, 2, 2, WindowLayer.Overlay);
		var cursor = new Window("cursor", 0, 0, 1, 1, WindowLayer.Cursor);
		var normal = new Window("normal", 0, 0, 3, 3);
		overlay.Client.Fill(0, 0, 2, 2, 0xFF00FF00);
		cursor.Client.Fill(0, 0, 1, 1, 0xFFFFFFFF);
		normal.Client.Fill(0, 0, 3, 3, 0xFFFF0000);
		compositor.Add(cursor);
		compositor.Add(overlay);
		compositor.Add(normal);
		compositor.Raise(normal);
		compositor.Render();
		Assert.Equal(0xFFFFFFFFu, display.Frame.GetPixel(0, 0));
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(1, 0));
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(2, 0));
		Assert.Same(overlay, compositor.HitTest(0, 0));
	}

	[Fact]
	public void StartMenuOverlayOpensSelectsEntriesAndRestoresUnderlyingPixels()
	{
		var display = new WideDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 240, 30, 0xFF00FF00);
		var menu = new StartMenu(compositor, new GlyphCache(new SolidGlyphs()), "Nova", 0, 0, 120, 30);
		menu.Add("Terminal");
		menu.Add("About");
		menu.Redraw();
		Assert.Equal(-1, menu.HitTest(5, 21));
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(115, 10));
		menu.SetVisible(true);
		compositor.Render();
		Assert.Equal(0xFF33435Cu, display.Frame.GetPixel(115, 10));
		Assert.Equal(0, menu.HitTest(5, 21));
		Assert.Equal(-1, menu.HitTest(5, 30));
		Assert.Equal(-1, menu.HitTest(5, 5));
		menu.SetVisible(false);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(115, 10));
	}

	[Fact]
	public void CompactStartMenuSelectsAllTenRows()
	{
		var menu = new StartMenu(new Compositor(new WideDisplay()), new GlyphCache(new SolidGlyphs()), "Nova", 0, 0, 120, 200, itemHeight: 18);
		for (var index = 0; index < 10; index++)
			menu.Add("Item");
		menu.Redraw();
		menu.SetVisible(true);
		for (var index = 0; index < 10; index++)
		{
			Assert.Equal(index, menu.HitTest(5, 20 + index * 18));
			Assert.Equal(index, menu.HitTest(5, 37 + index * 18));
		}
		Assert.Equal(-1, menu.HitTest(5, 200));
	}

	[Fact]
	public void CompactStartMenuSelectsElevenRowsWithinSmallDesktop()
	{
		var menu = new StartMenu(new Compositor(new WideDisplay()), new GlyphCache(new SolidGlyphs()), "Nova", 0, 0, 220, 200, itemHeight: 16);
		for (var index = 0; index < 11; index++)
			menu.Add("Item");
		menu.Redraw();
		menu.SetVisible(true);
		for (var index = 0; index < 11; index++)
		{
			Assert.Equal(index, menu.HitTest(5, 20 + index * 16));
			Assert.Equal(index, menu.HitTest(5, 35 + index * 16));
		}
		Assert.Equal(-1, menu.HitTest(5, 196));
	}

	[Fact]
	public void TaskbarDrawsStartButtonLabel()
	{
		var compositor = new Compositor(new WideDisplay());
		var taskbar = new Taskbar(compositor, new GlyphCache(new CharacterGlyphs()), 0, 0, 240, 24);
		taskbar.Redraw();
		var surface = taskbar.SurfaceWindow.Client;
		for (var index = 0; index < 5; index++)
		{
			byte actual = 0;
			for (var bit = 0; bit < 8; bit++)
				if (surface.GetPixel(12 + index * 8 + bit, 4) == 0xFFFFFFFF)
					actual |= (byte)(0x80 >> bit);
			Assert.Equal((byte)"Start"[index], actual);
		}
	}

	[Theory]
	[InlineData(64, 196, 219)]
	[InlineData(32, 212, 235)]
	[InlineData(16, 228, 237)]
	public void TaskbarCentersCpuLabelWhenItFitsAndClipsWhenNarrow(int width, int first, int last)
	{
		var compositor = new Compositor(new WideDisplay());
		var manager = new WindowManager(compositor);
		var window = manager.Create("CPU", 0, 0, 2, 2, 1);
		var taskbar = new Taskbar(compositor, new GlyphCache(new SolidGlyphs()), 0, 0, 240, 24);
		taskbar.Add(window, "CPU", width, pinned: true, centerLabel: true);
		taskbar.Redraw();
		var surface = taskbar.SurfaceWindow.Client;
		Assert.NotEqual(0xFFF5F9FFu, surface.GetPixel(first - 1, 8));
		for (var x = first; x <= last; x++)
			Assert.Equal(0xFFF5F9FFu, surface.GetPixel(x, 8));
		Assert.NotEqual(0xFFF5F9FFu, surface.GetPixel(last + 1, 8));
		Assert.Same(window, taskbar.HitWindow(240 - width, 8));
	}

	[Fact]
	public void TaskbarTracksFocusVisibilityAndWindowTargets()
	{
		var display = new WideDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		var first = manager.Create("first", 0, 0, 2, 2, 1);
		var second = manager.Create("second", 0, 0, 2, 2, 1);
		var taskbar = new Taskbar(compositor, new GlyphCache(new SolidGlyphs()), 0, 0, 240, 24);
		taskbar.Add(first, "one", 88);
		taskbar.Add(second, "two", 80, false);
		Assert.Throws<ArgumentException>(() => taskbar.Add(first, "duplicate", 10));
		manager.Focus(first);
		taskbar.Redraw();
		compositor.Render();
		Assert.True(taskbar.IsStartButton(4, 4));
		Assert.Same(first, taskbar.HitWindow(65, 1));
		Assert.Null(taskbar.HitWindow(153, 1));
		Assert.Equal(0xFF58DEFFu, display.Frame.GetPixel(108, 19));
		taskbar.SetEntryVisible(second, true);
		manager.Focus(second);
		taskbar.Redraw();
		compositor.Render();
		Assert.Equal(0xFF829BC2u, display.Frame.GetPixel(108, 19));
		Assert.Equal(0xFF58DEFFu, display.Frame.GetPixel(192, 19));
		Assert.Same(second, taskbar.HitWindow(153, 1));
		compositor.Resize(taskbar.SurfaceWindow, 144, 24);
		taskbar.Redraw();
		compositor.Render();
		Assert.Same(first, taskbar.HitWindow(103, 10));
		Assert.Same(second, taskbar.HitWindow(104, 10));
		Assert.Equal(0xFF58DEFFu, display.Frame.GetPixel(124, 19));
		taskbar.Remove(first);
		Assert.Same(second, taskbar.HitWindow(65, 1));
		Assert.Null(taskbar.HitWindow(65, 24));
	}

	[Fact]
	public void TaskbarPinsLaunchersAtRightAndCompressesWithoutOverlap()
	{
		var display = new WideDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		var terminal = manager.Create("terminal", 0, 0, 2, 2, 1);
		var tasks = manager.Create("tasks", 0, 0, 2, 2, 1);
		var files = manager.Create("files", 0, 0, 2, 2, 1);
		manager.SetVisible(tasks, false);
		manager.SetVisible(files, false);
		var taskbar = new Taskbar(compositor, new GlyphCache(new SolidGlyphs()), 0, 0, 240, 24);
		taskbar.Add(terminal, "term", 40);
		taskbar.Add(tasks, "tasks", 48, pinned: true);
		taskbar.Add(files, "files", 48, pinned: true);
		taskbar.Redraw();
		Assert.Same(terminal, taskbar.HitWindow(64, 10));
		Assert.Null(taskbar.HitWindow(120, 10));
		Assert.Same(tasks, taskbar.HitWindow(144, 10));
		Assert.Same(files, taskbar.HitWindow(192, 10));
		compositor.Resize(taskbar.SurfaceWindow, 160, 24);
		taskbar.Redraw();
		Assert.Same(terminal, taskbar.HitWindow(95, 10));
		Assert.Same(tasks, taskbar.HitWindow(96, 10));
		Assert.Same(files, taskbar.HitWindow(128, 10));
		Assert.Null(taskbar.HitWindow(160, 10));
	}

	[Fact]
	public void TaskbarStatusReservesSpaceAndDoesNotInterceptWindowTargets()
	{
		var display = new WideDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		var terminal = manager.Create("terminal", 0, 0, 2, 2, 1);
		var tasks = manager.Create("tasks", 0, 0, 2, 2, 1);
		var files = manager.Create("files", 0, 0, 2, 2, 1);
		var taskbar = new Taskbar(compositor, new GlyphCache(new SolidGlyphs()), 0, 0, 240, 24);
		taskbar.Add(terminal, "term", 40);
		taskbar.Add(tasks, "tasks", 48, pinned: true);
		taskbar.Add(files, "files", 48, pinned: true);
		taskbar.SetStatus("CPU 42%");
		Assert.Equal(0xFFF5F9FFu, taskbar.SurfaceWindow.Client.GetPixel(172, 4));
		Assert.Same(terminal, taskbar.HitWindow(64, 10));
		Assert.Same(tasks, taskbar.HitWindow(100, 10));
		Assert.Same(files, taskbar.HitWindow(134, 10));
		Assert.Null(taskbar.HitWindow(168, 10));
		compositor.Resize(taskbar.SurfaceWindow, 160, 24);
		taskbar.Redraw();
		Assert.Same(terminal, taskbar.HitWindow(64, 10));
		Assert.Same(tasks, taskbar.HitWindow(72, 10));
		Assert.Same(files, taskbar.HitWindow(80, 10));
		Assert.Null(taskbar.HitWindow(88, 10));
		compositor.Resize(taskbar.SurfaceWindow, 100, 24);
		taskbar.Redraw();
		Assert.Same(terminal, taskbar.HitWindow(64, 10));
		Assert.Same(tasks, taskbar.HitWindow(65, 10));
		Assert.Same(files, taskbar.HitWindow(66, 10));
		Assert.Null(taskbar.HitWindow(67, 10));
		compositor.Resize(taskbar.SurfaceWindow, 160, 24);
		taskbar.SetStatus(null);
		Assert.Same(files, taskbar.HitWindow(128, 10));
	}

	[Fact]
	public void BitmapTextClipsGlyphsToSurfaceAndRequestedRectangle()
	{
		var surface = new Surface(8, 8, 10);
		var glyphs = new GlyphCache(new SolidGlyphs());
		BitmapText.Draw(surface, glyphs, "X", -2, -4, 0xFFFFFFFF, new Rectangle(2, 1, 3, 4));
		for (var y = 0; y < 8; y++)
			for (var x = 0; x < 8; x++)
				Assert.Equal(x >= 2 && x < 5 && y >= 1 && y < 5 ? 0xFFFFFFFFu : 0u, surface.GetPixel(x, y));
		BitmapText.Draw(surface, glyphs, "X", int.MaxValue, int.MinValue, 0xFFFFFFFF, new Rectangle(0, 0, 8, 8));
		Assert.Equal(0u, surface.GetPixel(7, 7));
	}

	[Fact]
	public void WindowShadowsFollowGeometryAndDoNotInterceptInput()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		var underneath = new Window("underneath", 0, 0, 6, 4);
		underneath.Client.Fill(0, 0, 6, 4, 0xFF00FF00);
		compositor.Add(underneath);
		var window = manager.Create("shadowed", -3, -3, 3, 3, 1, true);
		compositor.Render();
		Assert.Equal(0xFF00AF00u, display.Frame.GetPixel(1, 1));
		Assert.Same(underneath, compositor.HitTest(1, 1));
		manager.Move(window, -2, -3);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(1, 1));
		Assert.Equal(0xFF00AF00u, display.Frame.GetPixel(3, 1));
		manager.Minimize(window);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(3, 1));
		manager.Restore(window);
		compositor.Render();
		Assert.Equal(0xFF00AF00u, display.Frame.GetPixel(3, 1));
		manager.Resize(window, 1, 1);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(3, 1));
		manager.Close(window);
	}

	[Fact]
	public void WindowShadowDoesNotDarkenTransparentClientInterior()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		compositor.Background.Fill(0, 0, 6, 4, 0xFFFFFFFF);
		manager.Create("transparent", -3, -3, 6, 5, 1, true);
		compositor.Render();
		Assert.Equal(0xFFFFFFFFu, display.Frame.GetPixel(1, 1));
		Assert.Equal(0xFFAFAFAFu, display.Frame.GetPixel(3, 1));
	}

	[Fact]
	public void MovingClippedShadowsMatchesFullComposition()
	{
		var display = new WideDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		compositor.Background.Fill(0, 0, display.Width, display.Height, 0xFFFFFFFF);
		var window = manager.Create("shadow", 0, 0, 6, 5, 3, true);
		window.TitleBar.Client.Fill(0, 0, 6, 3, 0xFFFF0000);
		window.Client.Client.Fill(0, 0, 6, 5, 0xFFFF0000);
		var random = new Random(732);
		for (var iteration = 0; iteration < 100; iteration++)
		{
			var wx = random.Next(-8, 18);
			var wy = random.Next(-8, 18);
			manager.Move(window, wx, wy);
			compositor.Render();
			for (var y = 0; y < 20; y++)
				for (var x = 0; x < 20; x++)
				{
					var sx = x - wx - 4;
					var sy = y - wy - 4;
					var shadow = sx >= 0 && sx < 6 && sy >= 0 && sy < 8 && (sx >= 2 || sy >= 4);
					var inside = x >= wx && x < wx + 6 && y >= wy && y < wy + 8;
					var expected = inside ? 0xFFFF0000u : shadow ? 0xFFAFAFAFu : 0xFFFFFFFFu;
					Assert.Equal(expected, display.Frame.GetPixel(x, y));
				}
		}
	}

	[Fact]
	public void TitleBarsRenderFocusAndClipTextAroundControls()
	{
		var compositor = new Compositor(new FakeDisplay());
		var manager = new WindowManager(compositor);
		var window = manager.Create("window", 0, 0, 64, 2, 20);
		var glyphs = new GlyphCache(new SolidGlyphs());
		var controls = WindowControls.Minimize | WindowControls.Maximize;
		WindowTitleBar.Draw(window, glyphs, "a very long title", controls);
		Assert.Equal(0u, window.TitleBar.Client.GetPixel(0, 0));
		var antialiasedCorner = window.TitleBar.Client.GetPixel(3, 0);
		Assert.InRange(antialiasedCorner >> 24, 1u, 0xDFu);
		Assert.Equal(0xE0313846u, window.TitleBar.Client.GetPixel(4, 0));
		Assert.Equal(0xFFFFFFFFu, window.TitleBar.Client.GetPixel(4, 2));
		Assert.Equal(0xE0313846u, window.TitleBar.Client.GetPixel(24, 2));
		Assert.Equal(0xFFFFFFFFu, window.TitleBar.Client.GetPixel(30, 2));
		manager.Focus(window);
		WindowTitleBar.Draw(window, glyphs, "title", controls);
		Assert.Equal(0xE02A4879u, window.TitleBar.Client.GetPixel(4, 0));
		Assert.Equal(WindowTitleHit.None, WindowTitleBar.HitTest(window, controls, 0, 0));
		Assert.Equal(WindowTitleHit.Title, WindowTitleBar.HitTest(window, controls, 3, 0));
		Assert.Equal(WindowTitleHit.Title, WindowTitleBar.HitTest(window, controls, 4, 0));
		Assert.Equal(WindowTitleHit.Title, WindowTitleBar.HitTest(window, controls, 4, 2));
		Assert.Equal(WindowTitleHit.Minimize, WindowTitleBar.HitTest(window, controls, 24, 2));
		Assert.Equal(WindowTitleHit.Maximize, WindowTitleBar.HitTest(window, controls, 44, 2));
		Assert.Equal(WindowTitleHit.None, WindowTitleBar.HitTest(window, controls, 64, 2));
	}

	[Fact]
	public void TranslucentTitleBarBlendsWithDesktopBackground()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 6, 4, 0xFFFFFFFF);
		var manager = new WindowManager(compositor);
		var window = manager.Create("window", 0, 0, 32, 2, 20);
		manager.Focus(window);
		WindowTitleBar.Draw(window, new GlyphCache(new SolidGlyphs()), "", WindowControls.None);
		compositor.Render();
		Assert.Equal(0xFFFFFFFFu, display.Frame.GetPixel(0, 0));
		Assert.Equal(0xFF496798u, display.Frame.GetPixel(4, 0));
		Assert.False(window.TitleBar.Client.IsOpaque);
	}

	[Fact]
	public void RoundedTitleCornersPermitInputToUnderlyingWindow()
	{
		var compositor = new Compositor(new FakeDisplay());
		var manager = new WindowManager(compositor);
		var underneath = new Window("underneath", 0, 0, 6, 4);
		compositor.Add(underneath);
		var window = manager.Create("top", 0, 0, 6, 1, 3);
		WindowTitleBar.Draw(window, new GlyphCache(new SolidGlyphs()), "", WindowControls.None);
		Assert.Same(underneath, compositor.HitTest(0, 0));
		Assert.NotEqual(0u, window.TitleBar.Client.GetPixel(2, 0));
		Assert.Same(window.TitleBar, compositor.HitTest(2, 0));
	}

	[Fact]
	public void ResizingManagedWindowRebindsTitleBarCanvas()
	{
		var manager = new WindowManager(new Compositor(new WideDisplay()));
		var window = manager.Create("window", 0, 0, 6, 1, 3);
		var glyphs = new GlyphCache(new SolidGlyphs());
		WindowTitleBar.Draw(window, glyphs, "", WindowControls.None);

		manager.Resize(window, 8, 1);
		WindowTitleBar.Draw(window, glyphs, "", WindowControls.None);

		Assert.Equal(0xE0313846u, window.TitleBar.Client.GetPixel(7, 2));
	}

	[Fact]
	public void ManagedWindowsKeepTitleAndClientTogetherThroughLifecycle()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		var manager = new WindowManager(compositor);
		var first = manager.Create("first", 0, 0, 3, 2, 1);
		var second = manager.Create("second", 1, 0, 3, 2, 1);
		first.TitleBar.Client.Fill(0, 0, 3, 1, 0xFFFF0000);
		first.Client.Client.Fill(0, 0, 3, 2, 0xFFFF0000);
		second.TitleBar.Client.Fill(0, 0, 3, 1, 0xFF00FF00);
		second.Client.Client.Fill(0, 0, 3, 2, 0xFF00FF00);
		manager.Focus(first);
		compositor.Render();
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(1, 0));
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(1, 1));
		manager.Move(first, 2, 1);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(1, 0));
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(2, 1));
		Assert.Equal(0xFFFF0000u, display.Frame.GetPixel(2, 2));
		manager.Minimize(first);
		Assert.False(first.TitleBar.Visible);
		Assert.False(first.Client.Visible);
		manager.Restore(first);
		Assert.True(first.TitleBar.Visible);
		Assert.True(first.Client.Visible);
		manager.Close(first);
		compositor.Render();
		Assert.Equal(0xFF00FF00u, display.Frame.GetPixel(2, 1));
		Assert.Throws<ArgumentException>(() => manager.Move(first, 0, 0));
	}

	[Fact]
	public void ManagedMaximizeAndRestorePreserveGeometryAndMinimizedState()
	{
		var manager = new WindowManager(new Compositor(new FakeDisplay()));
		var window = manager.Create("window", 1, 1, 2, 2, 1);
		manager.Maximize(window, new Rectangle(0, 0, 6, 4));
		Assert.True(window.IsMaximized);
		Assert.Equal(6, window.TitleBar.Client.Width);
		Assert.Equal(3, window.Client.Client.Height);
		manager.Minimize(window);
		manager.Restore(window);
		Assert.True(window.IsMaximized);
		Assert.True(window.Client.Visible);
		manager.Restore(window);
		Assert.False(window.IsMaximized);
		Assert.Equal(1, window.TitleBar.X);
		Assert.Equal(1, window.TitleBar.Y);
		Assert.Equal(2, window.Client.Y);
		Assert.Equal(2, window.Client.Client.Width);
		Assert.Equal(2, window.Client.Client.Height);
	}

	[Fact]
	public void ManagedWindowsRejectInvalidOperationsWithoutChangingGeometry()
	{
		var compositor = new Compositor(new FakeDisplay());
		var manager = new WindowManager(compositor);
		var other = new WindowManager(compositor);
		var window = manager.Create("window", 1, 1, 2, 2, 1);
		Assert.Throws<ArgumentException>(() => other.Focus(window));
		Assert.Throws<ArgumentOutOfRangeException>(() => manager.Move(window, 0, int.MaxValue));
		Assert.Throws<ArgumentOutOfRangeException>(() => manager.Resize(window, int.MaxValue, 2));
		Assert.Throws<ArgumentException>(() => manager.Maximize(window, new Rectangle(0, 0, 2, 1)));
		Assert.Equal(1, window.TitleBar.X);
		Assert.Equal(1, window.TitleBar.Y);
		Assert.Equal(2, window.TitleBar.Client.Width);
		Assert.Equal(2, window.Client.Client.Width);
	}

	[Fact]
	public void ManagedWindowCreationRequiresCapacityForBothSurfaces()
	{
		var compositor = new Compositor(new FakeDisplay());
		var manager = new WindowManager(compositor);
		for (var i = 0; i < 31; i++)
			manager.Create("window", 0, 0, 1, 1, 1);
		var overlay = new Window("overlay", 0, 0, 1, 1, WindowLayer.Overlay);
		compositor.Add(overlay);
		Assert.Throws<InvalidOperationException>(() => manager.Create("overflow", 0, 0, 1, 1, 1));
		Assert.Same(overlay, compositor.HitTest(0, 0));
		compositor.Remove(overlay);
		var last = manager.Create("last", 0, 0, 1, 1, 1);
		Assert.Same(last.Client, compositor.HitTest(0, 1));
	}

	[Fact]
	public void ManagedHitTestingRespectsStackingAndTranslatesCoordinates()
	{
		var compositor = new Compositor(new FakeDisplay());
		var manager = new WindowManager(compositor);
		var first = manager.Create("first", 0, 0, 3, 2, 1);
		var second = manager.Create("second", 1, 0, 3, 2, 1);
		Assert.True(manager.TryHitTest(2, 0, out var hit, out var title, out var x, out var y));
		Assert.Same(second, hit);
		Assert.True(title);
		Assert.Equal(1, x);
		Assert.Equal(0, y);
		manager.Focus(first);
		Assert.True(manager.TryHitTest(2, 1, out hit, out title, out x, out y));
		Assert.Same(first, hit);
		Assert.False(title);
		Assert.Equal(2, x);
		Assert.Equal(0, y);
		var overlay = new Window("overlay", 2, 1, 1, 1, WindowLayer.Overlay);
		compositor.Add(overlay);
		Assert.False(manager.TryHitTest(2, 1, out _, out _, out _, out _));
		compositor.Remove(overlay);
		manager.Close(first);
		Assert.True(manager.TryHitTest(2, 1, out hit, out _, out _, out _));
		Assert.Same(second, hit);
	}

	[Fact]
	public void IncrementalCompositionMatchesFullLayerEvaluation()
	{
		var display = new FakeDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 6, 4, 0xFF0000FF);
		var windows = new[]
		{
			new Window("a", -1, 0, 3, 3),
			new Window("b", 2, 1, 3, 2),
			new Window("c", 4, -1, 2, 4)
		};
		foreach (var window in windows)
		{
			window.Client.Fill(0, 0, window.Client.Width, window.Client.Height, 0xFFFF0000);
			compositor.Add(window);
		}
		var random = new Random(1234);
		for (var iteration = 0; iteration < 100; iteration++)
		{
			var index = random.Next(windows.Length);
			var window = windows[index];
			switch (random.Next(4))
			{
				case 0:
					compositor.Move(window, random.Next(-3, 7), random.Next(-3, 5));
					break;
				case 1:
					compositor.SetVisible(window, !window.Visible);
					break;
				case 2:
					compositor.Raise(window);
					for (var i = index; i < windows.Length - 1; i++)
						windows[i] = windows[i + 1];
					windows[windows.Length - 1] = window;
					break;
				default:
					window.Client.Fill(0, 0, window.Client.Width, window.Client.Height, 0xFF00FF00);
					compositor.InvalidateClient(window, new Rectangle(0, 0, window.Client.Width, window.Client.Height));
					break;
			}
			compositor.Render();
			for (var y = 0; y < display.Height; y++)
				for (var x = 0; x < display.Width; x++)
				{
					var expected = 0xFF0000FFu;
					foreach (var item in windows)
						if (item.Visible && x >= item.X && y >= item.Y && x - item.X < item.Client.Width && y - item.Y < item.Client.Height)
							expected = item.Client.GetPixel(x - item.X, y - item.Y);
					Assert.Equal(expected, display.Frame.GetPixel(x, y));
				}
		}
	}
}
