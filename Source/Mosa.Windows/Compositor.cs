// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Single-owner compositor. Callers must serialize mutations and presentation.</summary>
public sealed class Compositor
{
	private const int MaximumWindows = 64;
	private const int MaximumDamage = 32;
	private readonly IDisplay display;
	private Surface backbuffer;
	private readonly Window[] windows = new Window[MaximumWindows];
	private readonly Rectangle[] damage = new Rectangle[MaximumDamage];
	private int windowCount;
	private int damageCount;

	/// <summary>Background pixels must be opaque.</summary>
	public Surface Background { get; private set; }
	public Window FocusedWindow { get; private set; }
	public ulong FramesPresented { get; private set; }
	public ulong RegionsPresented { get; private set; }
	public ulong PixelsPresented { get; private set; }
	internal int AvailableWindowSlots => MaximumWindows - windowCount;

	public Compositor(IDisplay display)
	{
		this.display = display ?? throw new ArgumentNullException(nameof(display));
		ResizeDisplay();
	}

	/// <summary>Rebuilds screen surfaces without losing windows, stacking or focus.</summary>
	public void ResizeDisplay()
	{
		if (display.Width <= 0 || display.Height <= 0)
			throw new ArgumentOutOfRangeException(nameof(display));
		damageCount = 0;
		Background = new Surface(display.Width, display.Height, display.Width);
		Background.Fill(0, 0, display.Width, display.Height, 0xFF000000);
		backbuffer = new Surface(display.Width, display.Height, display.Width);
		Invalidate(new Rectangle(0, 0, display.Width, display.Height));
	}

	public void Add(Window window)
	{
		if (window == null)
			throw new ArgumentNullException(nameof(window));
		if (windowCount == MaximumWindows)
			throw new InvalidOperationException("Window capacity exceeded.");
		for (var i = 0; i < windowCount; i++)
			if (windows[i] == window)
				throw new InvalidOperationException("Window is already present.");
		var insert = windowCount;
		while (insert > 0 && windows[insert - 1].Layer > window.Layer)
		{
			windows[insert] = windows[insert - 1];
			insert--;
		}
		windows[insert] = window;
		windowCount++;
		Invalidate(Bounds(window));
	}

	public void Remove(Window window)
	{
		var index = IndexOf(window);
		Invalidate(Bounds(window));
		if (FocusedWindow == window)
		{
			window.IsFocused = false;
			FocusedWindow = null;
		}
		for (var i = index; i < windowCount - 1; i++)
			windows[i] = windows[i + 1];
		windows[--windowCount] = null;
	}

	public void Move(Window window, int x, int y)
	{
		IndexOf(window);
		Invalidate(Bounds(window));
		window.X = x;
		window.Y = y;
		Invalidate(Bounds(window));
	}

	public void Resize(Window window, int width, int height)
	{
		IndexOf(window);
		var replacement = new Surface(width, height, width);
		replacement.Blit(window.Client, 0, 0, 0, 0, window.Client.Width, window.Client.Height);
		ReplaceClient(window, replacement);
	}

	internal void ReplaceClient(Window window, Surface replacement)
	{
		IndexOf(window);
		Invalidate(Bounds(window));
		window.Client = replacement;
		Invalidate(Bounds(window));
	}

	internal void ResizeShadow(Window window, int width, int height)
	{
		IndexOf(window);
		if (window.ShadowBorderWidth == 0 || width <= 0 || height <= 0)
			throw new ArgumentOutOfRangeException();
		Invalidate(Bounds(window));
		window.ShadowWidth = width;
		window.ShadowHeight = height;
		Invalidate(Bounds(window));
	}

	public void SetVisible(Window window, bool visible)
	{
		IndexOf(window);
		if (window.Visible == visible)
			return;
		Invalidate(Bounds(window));
		window.Visible = visible;
		if (visible)
			window.IsMinimized = false;
		if (!visible && FocusedWindow == window)
		{
			window.IsFocused = false;
			FocusedWindow = null;
		}
	}

	public void Focus(Window window)
	{
		IndexOf(window);
		if (!window.Visible)
			throw new InvalidOperationException("Cannot focus an invisible window.");
		if (FocusedWindow != null && FocusedWindow != window)
		{
			FocusedWindow.IsFocused = false;
			Invalidate(Bounds(FocusedWindow));
		}
		FocusedWindow = window;
		window.IsFocused = true;
		Raise(window);
	}

	public Window HitTest(int x, int y)
	{
		for (var i = windowCount - 1; i >= 0; i--)
		{
			var window = windows[i];
			if (window.Visible && window.AcceptsInput && window.Layer != WindowLayer.Cursor && x >= window.X && y >= window.Y
				&& (long)x < (long)window.X + window.Client.Width && (long)y < (long)window.Y + window.Client.Height)
			{
				if (!window.IgnoreTransparentPixels || (window.Client.GetPixel(x - window.X, y - window.Y) >> 24) >= 128)
					return window;
			}
		}
		return null;
	}

	/// <summary>Conservatively checks for complete coverage by one opaque higher layer.</summary>
	public bool IsFullyOccluded(Window window)
	{
		var index = IndexOf(window);
		if (!window.Visible)
			return true;
		var visible = Bounds(window).Intersect(new Rectangle(0, 0, display.Width, display.Height));
		if (visible.IsEmpty)
			return true;
		for (var i = index + 1; i < windowCount; i++)
		{
			var other = windows[i];
			if (!other.Visible || !other.Client.IsOpaque)
				continue;
			var overlap = visible.Intersect(Bounds(other));
			if (overlap.X == visible.X && overlap.Y == visible.Y
				&& overlap.Width == visible.Width && overlap.Height == visible.Height)
				return true;
		}
		return false;
	}

	public void Minimize(Window window)
	{
		IndexOf(window);
		window.IsMinimized = true;
		SetVisible(window, false);
	}

	public void Maximize(Window window, Rectangle workArea)
	{
		IndexOf(window);
		if (window.IsMaximized)
			return;
		if (workArea.IsEmpty)
			throw new ArgumentException("The work area must not be empty.", nameof(workArea));
		var bounds = Bounds(window);
		Resize(window, workArea.Width, workArea.Height);
		Move(window, workArea.X, workArea.Y);
		window.RestoreBounds = bounds;
		window.IsMaximized = true;
	}

	public void Restore(Window window)
	{
		IndexOf(window);
		if (window.IsMinimized)
		{
			window.IsMinimized = false;
			SetVisible(window, true);
			return;
		}
		if (!window.IsMaximized)
			return;
		var bounds = window.RestoreBounds;
		Resize(window, bounds.Width, bounds.Height);
		Move(window, bounds.X, bounds.Y);
		window.IsMaximized = false;
	}

	public void Raise(Window window)
	{
		var index = IndexOf(window);
		var last = index;
		while (last + 1 < windowCount && windows[last + 1].Layer == window.Layer)
			last++;
		for (var i = index; i < last; i++)
			windows[i] = windows[i + 1];
		windows[last] = window;
		Invalidate(Bounds(window));
	}

	public void InvalidateClient(Window window, Rectangle region)
	{
		IndexOf(window);
		if (!window.Visible)
			return;
		var clipped = region.Intersect(new Rectangle(0, 0, window.Client.Width, window.Client.Height));
		if (clipped.IsEmpty)
			return;
		var x = (long)window.X + clipped.X;
		var y = (long)window.Y + clipped.Y;
		if (x > int.MaxValue || y > int.MaxValue)
			return;
		Invalidate(new Rectangle((int)x, (int)y, clipped.Width, clipped.Height));
	}

	public void Invalidate(Rectangle region)
	{
		region = region.Intersect(new Rectangle(0, 0, display.Width, display.Height));
		if (region.IsEmpty)
			return;
		for (var i = 0; i < damageCount;)
		{
			var other = damage[i];
			var right = (long)region.X + region.Width;
			var bottom = (long)region.Y + region.Height;
			var otherRight = (long)other.X + other.Width;
			var otherBottom = (long)other.Y + other.Height;
			if (right < other.X || otherRight < region.X || bottom < other.Y || otherBottom < region.Y)
			{
				i++;
				continue;
			}
			var left = Math.Min(region.X, other.X);
			var top = Math.Min(region.Y, other.Y);
			region = new Rectangle(left, top, (int)(Math.Max(right, otherRight) - left), (int)(Math.Max(bottom, otherBottom) - top));
			damage[i] = damage[--damageCount];
			i = 0;
		}
		if (damageCount == MaximumDamage)
		{
			damage[0] = new Rectangle(0, 0, display.Width, display.Height);
			damageCount = 1;
			return;
		}
		damage[damageCount++] = region;
	}

	public void Render()
	{
		for (var i = 0; i < damageCount; i++)
		{
			var region = damage[i];
			backbuffer.Fill(region.X, region.Y, region.Width, region.Height, 0xFF000000);
			backbuffer.Blit(Background, region.X, region.Y, region.X, region.Y, region.Width, region.Height);
			for (var j = 0; j < windowCount; j++)
			{
				var window = windows[j];
				if (!window.Visible)
					continue;
				var clip = region.Intersect(Bounds(window));
				if (!clip.IsEmpty)
					BlitWindow(window, clip);
			}
		}
		if (damageCount != 0)
		{
			display.Present(backbuffer, damage, damageCount);
			FramesPresented++;
			RegionsPresented += (uint)damageCount;
			for (var i = 0; i < damageCount; i++)
				PixelsPresented += (ulong)(uint)damage[i].Width * (uint)damage[i].Height;
		}
		damageCount = 0;
	}

	private int IndexOf(Window window)
	{
		for (var i = 0; i < windowCount; i++)
			if (windows[i] == window)
				return i;
		throw new ArgumentException("Window is not present.", nameof(window));
	}

	private void BlitWindow(Window window, Rectangle clip)
	{
		var local = new Rectangle(clip.X - window.X, clip.Y - window.Y, clip.Width, clip.Height);
		var border = window.ShadowBorderWidth;
		if (border == 0)
		{
			backbuffer.Blit(window.Client, local.X, local.Y, clip.X, clip.Y, local.Width, local.Height);
			return;
		}
		var right = Math.Min(border, window.ShadowWidth);
		var bottom = Math.Min(border, window.ShadowHeight);
		BlitShadowPart(window, local, clip, new Rectangle(window.ShadowWidth - right, 0, right, window.ShadowHeight));
		BlitShadowPart(window, local, clip, new Rectangle(0, window.ShadowHeight - bottom, window.ShadowWidth - right, bottom));
	}

	private void BlitShadowPart(Window window, Rectangle local, Rectangle clip, Rectangle part)
	{
		var area = local.Intersect(part);
		if (!area.IsEmpty)
			backbuffer.BlendFill(clip.X + (area.X - local.X), clip.Y + (area.Y - local.Y),
				area.Width, area.Height, window.Client.GetPixel(0, 0));
	}

	private static Rectangle Bounds(Window window) => window.ShadowBorderWidth == 0
		? new Rectangle(window.X, window.Y, window.Client.Width, window.Client.Height)
		: new Rectangle(window.X, window.Y, window.ShadowWidth, window.ShadowHeight);
}
