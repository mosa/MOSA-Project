// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;

namespace Mosa.UnitTests;

public static class WindowsSurfaceTests
{
	private sealed class TestDisplay : IDisplay
	{
		public int Width => 8;
		public int Height => 8;
		public Surface Frame { get; } = new Surface(8, 8, 8);

		public void Present(Surface surface, Rectangle[] regions, int count)
		{
			for (var i = 0; i < count; i++)
			{
				var region = regions[i];
				Frame.Blit(surface, region.X, region.Y, region.X, region.Y, region.Width, region.Height);
			}
		}
	}

	[MosaUnitTest]
	public static uint CopyAndBlend()
	{
		var destination = new Surface(3, 2, 4);
		var source = new Surface(1, 1, 1);
		destination.Fill(0, 0, 3, 2, 0xFF0000FF);
		source.SetPixel(0, 0, 0x80008000);
		destination.Blit(source, 0, 0, 1, 0, 1, 1);
		destination.Copy(1, 0, 2, 1, 1, 1);
		return destination.GetPixel(2, 1);
	}

	[MosaUnitTest]
	public static int ConsoleWraparound()
	{
		var buffer = new ConsoleBuffer(4, 2, 3, 0xFFFFFFFF, 0xFF000000);
		buffer.Write("a\nb\nc\nd");
		return buffer.GetVisibleCell(0, 0).Character * 256 + buffer.GetVisibleCell(0, 1).Character;
	}

	[MosaUnitTest]
	public static int ConsoleSnapshot()
	{
		var session = new ConsoleSession(4, 2, 3, 0xFFFFFFFF, 0xFF000000);
		var snapshot = new Mosa.Windows.ConsoleSnapshot(4, 2);
		session.Write("hello");
		session.Capture(snapshot);
		return snapshot.GetVisibleCell(0, 0).Character * 256 + snapshot.GetVisibleCell(0, 1).Character;
	}

	[MosaUnitTest]
	public static int ConsolePositionAndResize()
	{
		var session = new ConsoleSession(4, 2, 4, 0xFFFFFFFF, 0xFF000000);
		session.Write("a\nb\nc\x1b[1;2HX");
		session.Resize(6, 2, 4);
		var snapshot = new ConsoleSnapshot(6, 2);
		session.Capture(snapshot);
		return snapshot.GetVisibleCell(1, 0).Character * 256 + snapshot.GetVisibleCell(0, 1).Character;
	}

	[MosaUnitTest]
	public static bool ConsoleByteBatch()
	{
		var session = new ConsoleSession(8, 1, 2, 0xFFFFFFFF, 0xFF000000);
		var snapshot = new ConsoleSnapshot(8, 1);
		if (!session.WriteBytes("\x1b[92mX"))
			return false;
		session.Capture(snapshot);
		return snapshot.GetVisibleCell(0, 0).Character == 'X'
			&& snapshot.GetVisibleCell(0, 0).Foreground == 0xFF55FF55;
	}

	[MosaUnitTest]
	public static bool ManagedShadowMove()
	{
		var display = new TestDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 8, 8, 0xFF00FF00);
		var manager = new WindowManager(compositor);
		var window = manager.Create("test", 0, 0, 2, 2, 1, true);
		window.Client.Client.Fill(0, 0, 2, 2, 0xFFFF0000);
		compositor.Render();
		if (display.Frame.GetPixel(4, 4) != 0xFF00AF00 || compositor.HitTest(4, 4) != null)
			return false;
		manager.Move(window, 1, 0);
		compositor.Render();
		if (display.Frame.GetPixel(4, 4) != 0xFF00FF00 || display.Frame.GetPixel(5, 4) != 0xFF00AF00)
			return false;
		manager.Minimize(window);
		compositor.Render();
		return display.Frame.GetPixel(5, 4) == 0xFF00FF00;
	}

	[MosaUnitTest]
	public static bool ConsoleCellReturn()
	{
		var cell = CreateCell('X', 0x12345678, 0x9ABCDEF0);
		return cell.Character == 'X' && cell.Foreground == 0x12345678 && cell.Background == 0x9ABCDEF0;
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	private static ConsoleCell CreateCell(char character, uint foreground, uint background)
	{
		return new ConsoleCell(character, foreground, background);
	}

	[MosaUnitTest]
	public static int ConsoleResizeCell()
	{
		var buffer = new ConsoleBuffer(4, 2, 4, 0xFFFFFFFF, 0xFF000000);
		buffer.Write("a\nb\nc");
		buffer.SetCursorPosition(1, 0);
		buffer.Write('X');
		buffer = buffer.Resize(6, 2, 4);
		return buffer.GetVisibleCell(1, 0).Character * 256 + buffer.GetVisibleCell(0, 1).Character;
	}

	[MosaUnitTest]
	public static uint ShadowBlend()
	{
		var surface = new Surface(1, 1, 1);
		surface.Fill(0, 0, 1, 1, 0xFF00FF00);
		surface.BlendFill(0, 0, 1, 1, 0x50000000);
		return surface.GetPixel(0, 0);
	}

	[MosaUnitTest]
	public static uint ManagedShadowInitialPixel()
	{
		var display = new TestDisplay();
		var compositor = new Compositor(display);
		compositor.Background.Fill(0, 0, 8, 8, 0xFF00FF00);
		var manager = new WindowManager(compositor);
		var window = manager.Create("test", 0, 0, 2, 2, 1, true);
		window.Client.Client.Fill(0, 0, 2, 2, 0xFFFF0000);
		compositor.Render();
		return display.Frame.GetPixel(4, 4);
	}
}
