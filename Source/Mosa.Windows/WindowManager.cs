// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Manages the geometry and stacking of title bars and their clients together.</summary>
/// <remarks>Like the compositor, this class is single-owner and requires serialized calls.</remarks>
public sealed class WindowManager
{
	private const int ShadowOffset = 4;
	private const uint ShadowColor = 0x50000000;
	private readonly Compositor compositor;
	private readonly ManagedWindow[] windows = new ManagedWindow[32];
	private int windowCount;

	public WindowManager(Compositor compositor)
	{
		this.compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
	}

	public ManagedWindow Create(string title, int x, int y, int width, int height, int titleHeight, bool shadow = false)
	{
		if (titleHeight <= 0 || (long)y + titleHeight > int.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(titleHeight));
		if (shadow && ((long)x + ShadowOffset > int.MaxValue || (long)y + ShadowOffset > int.MaxValue
			|| (long)height + titleHeight > int.MaxValue))
			throw new ArgumentOutOfRangeException();
		if (windowCount == windows.Length || compositor.AvailableWindowSlots < (shadow ? 3 : 2))
			throw new InvalidOperationException("Window capacity exceeded.");
		var titleBar = new Window(title, x, y, width, titleHeight);
		var client = new Window(title, x, y + titleHeight, width, height);
		var shadowWindow = shadow ? CreateShadow(x, y, width, height + titleHeight) : null;
		var window = new ManagedWindow(this, titleBar, client, shadowWindow);
		if (shadowWindow != null)
			compositor.Add(shadowWindow);
		compositor.Add(titleBar);
		compositor.Add(client);
		windows[windowCount++] = window;
		return window;
	}

	/// <summary>Finds the topmost managed window and returns coordinates local to the hit surface.</summary>
	/// <remarks>Unmanaged windows and overlays block hit testing of windows underneath them.</remarks>
	public bool TryHitTest(int x, int y, out ManagedWindow window, out bool titleBar, out int localX, out int localY)
	{
		var hit = compositor.HitTest(x, y);
		for (var i = 0; i < windowCount; i++)
		{
			var candidate = windows[i];
			if (hit != candidate.TitleBar && hit != candidate.Client)
				continue;
			window = candidate;
			titleBar = hit == candidate.TitleBar;
			localX = x - hit.X;
			localY = y - hit.Y;
			return true;
		}
		window = null;
		titleBar = false;
		localX = 0;
		localY = 0;
		return false;
	}

	public void Focus(ManagedWindow window)
	{
		Check(window);
		if (!window.Client.Visible)
			throw new InvalidOperationException("Cannot focus an invisible window.");
		if (window.Shadow != null)
			compositor.Raise(window.Shadow);
		compositor.Raise(window.TitleBar);
		compositor.Focus(window.Client);
	}

	public void Move(ManagedWindow window, int x, int y)
	{
		Check(window);
		if ((long)y + window.TitleBar.Client.Height > int.MaxValue
			|| (window.Shadow != null && ((long)x + ShadowOffset > int.MaxValue || (long)y + ShadowOffset > int.MaxValue)))
			throw new ArgumentOutOfRangeException(nameof(y));
		if (window.Shadow != null)
			compositor.Move(window.Shadow, x + ShadowOffset, y + ShadowOffset);
		compositor.Move(window.TitleBar, x, y);
		compositor.Move(window.Client, x, y + window.TitleBar.Client.Height);
	}

	public void ConstrainToDesktop(ManagedWindow window, int width, int height)
	{
		Check(window);
		var title = window.TitleBar;
		var x = Math.Max(0, Math.Min(title.X, width - title.Client.Width));
		var y = Math.Max(0, Math.Min(title.Y, height - title.Client.Height - window.Client.Client.Height));
		if (x != title.X || y != title.Y)
			Move(window, x, y);
	}

	public void Resize(ManagedWindow window, int width, int height)
	{
		Check(window);
		var shadowHeight = (long)height + window.TitleBar.Client.Height;
		if (width <= 0 || height <= 0 || (long)width * height > int.MaxValue
			|| (long)width * window.TitleBar.Client.Height > int.MaxValue
			|| (window.Shadow != null && shadowHeight > int.MaxValue))
			throw new ArgumentOutOfRangeException();
		var title = new Surface(width, window.TitleBar.Client.Height, width);
		var client = new Surface(width, height, width);
		var titleCanvas = new Mosa.Windows.Graphics.Canvas(title, 64);
		title.Blit(window.TitleBar.Client, 0, 0, 0, 0, window.TitleBar.Client.Width, window.TitleBar.Client.Height);
		client.Blit(window.Client.Client, 0, 0, 0, 0, window.Client.Client.Width, window.Client.Client.Height);
		if (window.Shadow != null)
			compositor.ResizeShadow(window.Shadow, width, (int)shadowHeight);
		compositor.ReplaceClient(window.TitleBar, title);
		compositor.ReplaceClient(window.Client, client);
		window.TitleCanvas = titleCanvas;
	}

	public void SetVisible(ManagedWindow window, bool visible)
	{
		Check(window);
		if (window.Shadow != null)
			compositor.SetVisible(window.Shadow, visible);
		compositor.SetVisible(window.TitleBar, visible);
		compositor.SetVisible(window.Client, visible);
	}

	public void Minimize(ManagedWindow window)
	{
		Check(window);
		if (window.Shadow != null)
			compositor.Minimize(window.Shadow);
		compositor.Minimize(window.TitleBar);
		compositor.Minimize(window.Client);
	}

	public void Maximize(ManagedWindow window, Rectangle workArea)
	{
		Check(window);
		if (window.IsMaximized)
			return;
		var titleHeight = window.TitleBar.Client.Height;
		if (workArea.Width <= 0 || workArea.Height <= titleHeight
			|| (long)workArea.Y + titleHeight > int.MaxValue
			|| (window.Shadow != null && ((long)workArea.X + ShadowOffset > int.MaxValue
				|| (long)workArea.Y + ShadowOffset > int.MaxValue)))
			throw new ArgumentException("The work area must fit the title bar and client.", nameof(workArea));
		var old = new Rectangle(window.TitleBar.X, window.TitleBar.Y, window.Client.Client.Width, window.Client.Client.Height);
		Resize(window, workArea.Width, workArea.Height - titleHeight);
		Move(window, workArea.X, workArea.Y);
		window.RestoreBounds = old;
		window.IsMaximized = true;
	}

	public void Restore(ManagedWindow window)
	{
		Check(window);
		if (window.Client.IsMinimized)
		{
			if (window.Shadow != null)
				compositor.Restore(window.Shadow);
			compositor.Restore(window.TitleBar);
			compositor.Restore(window.Client);
		}
		else if (window.IsMaximized)
		{
			var bounds = window.RestoreBounds;
			Resize(window, bounds.Width, bounds.Height);
			Move(window, bounds.X, bounds.Y);
			window.IsMaximized = false;
		}
	}

	public void Close(ManagedWindow window)
	{
		Check(window);
		if (window.Shadow != null)
			compositor.Remove(window.Shadow);
		compositor.Remove(window.TitleBar);
		compositor.Remove(window.Client);
		window.Closed = true;
		for (var i = 0; i < windowCount; i++)
		{
			if (windows[i] != window)
				continue;
			windows[i] = windows[--windowCount];
			windows[windowCount] = null;
			break;
		}
	}

	private void Check(ManagedWindow window)
	{
		if (window == null)
			throw new ArgumentNullException(nameof(window));
		if (window.Owner != this || window.Closed)
			throw new ArgumentException("Window is not managed by this manager.", nameof(window));
	}

	private static Window CreateShadow(int x, int y, int width, int height)
	{
		var shadow = new Window("Shadow", x + ShadowOffset, y + ShadowOffset, 1, 1, WindowLayer.Normal, false);
		shadow.ShadowBorderWidth = ShadowOffset;
		shadow.ShadowWidth = width;
		shadow.ShadowHeight = height;
		shadow.Client.SetPixel(0, 0, ShadowColor);
		return shadow;
	}
}
