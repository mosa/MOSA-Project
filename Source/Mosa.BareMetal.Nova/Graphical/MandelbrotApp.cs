// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Independent Mandelbrot viewer with a reusable background renderer.</summary>
internal sealed class MandelbrotApp
{
	private const int Size = StressTestApp.MandelbrotSize;
	private const int ImageY = 48;
	private static int state;
	private static int cancel;
	private static int rows;
	private static int elapsedTenths = -1;
	private static uint[] work;
	private static double workReal, workImaginary, workSpan;
	private static bool started;
	private uint[] image;
	private double real = -2.0, imaginary = -1.5, span = 3.0;
	private double nextReal = -2.0, nextImaginary = -1.5, nextSpan = 3.0;
	private int imageTenths = -1;
	private bool open;
	private bool pending;

	internal void Open()
	{
		open = true;
		if (!started)
		{
			work = new uint[Size * Size];
			Scheduler.CreateThread(Run, "Mandelbrot viewer", SchedulerPriority.Low);
			started = true;
		}
		if (image == null)
			pending = true;
		Update();
	}

	internal void Close()
	{
		open = false;
		pending = false;
		if (Read(ref state) == 1)
			Interlocked.Exchange(ref cancel, 1);
	}

	internal void Update()
	{
		var current = Read(ref state);
		if (current == 2)
		{
			if (open && !pending)
			{
				var previous = image;
				image = work;
				work = previous ?? new uint[Size * Size];
				real = workReal;
				imaginary = workImaginary;
				span = workSpan;
				imageTenths = Read(ref elapsedTenths);
			}
			Interlocked.Exchange(ref state, 0);
			current = 0;
		}
		if (open && pending && current == 0)
		{
			workReal = nextReal;
			workImaginary = nextImaginary;
			workSpan = nextSpan;
			Interlocked.Exchange(ref cancel, 0);
			Interlocked.Exchange(ref rows, 0);
			Interlocked.Exchange(ref elapsedTenths, -1);
			pending = false;
			Interlocked.Exchange(ref state, 1);
		}
	}

	internal bool Click(int x, int y, int width, int height)
	{
		var size = ImageSize(width, height);
		var left = (width - size) / 2;
		if (image == null || pending || Read(ref state) != 0 || size == 0
			|| x < left || x >= left + size || y < ImageY || y >= ImageY + size)
			return false;
		nextReal = real;
		nextImaginary = imaginary;
		nextSpan = span;
		Zoom(ref nextReal, ref nextImaginary, ref nextSpan, x - left, y - ImageY, size);
		pending = true;
		Update();
		return true;
	}

	internal static void Zoom(ref double real, ref double imaginary, ref double span, int x, int y, int size)
	{
		var nextSpan = span / 2;
		real += span * x / size - nextSpan / 2;
		imaginary += span * y / size - nextSpan / 2;
		span = nextSpan;
	}

	internal void Render(Surface surface, GlyphCache glyphs)
	{
		var width = surface.Width;
		var height = surface.Height;
		surface.Fill(0, 0, width, height, 0xFF101820);
		var current = Read(ref state);
		var percent = current == 1 ? Read(ref rows) * 100 / Size : image == null ? 0 : 100;
		var elapsed = current == 1 ? Read(ref elapsedTenths) : imageTenths;
		Draw(surface, glyphs, 8, 4, "Progress " + percent + "%  Time " + StressTestApp.FormatUptime(elapsed));
		var barWidth = Math.Max(0, width - 16);
		surface.Fill(8, 25, barWidth, 10, 0xFF384050);
		surface.Fill(8, 25, barWidth * percent / 100, 10, 0xFF55FF55);
		var size = ImageSize(width, height);
		StressTestApp.DrawMandelbrot(surface, image, image == null ? 0 : Size, (width - size) / 2, ImageY, size);
	}

	private static int ImageSize(int width, int height) => Math.Max(0, Math.Min(width - 16, height - ImageY - 8));
	private static int Read(ref int value) => Interlocked.CompareExchange(ref value, 0, 0);
	private static void Draw(Surface surface, GlyphCache glyphs, int x, int y, string text) =>
		BitmapText.Draw(surface, glyphs, text, x, y, 0xFFFFFFFF, new Rectangle(0, 0, surface.Width, surface.Height));

	private static void Run()
	{
		for (;;)
		{
			if (Read(ref state) != 1)
			{
				Scheduler.IdleForStatistics();
				continue;
			}
			var timed = Platform.TryGetUptime(out var start);
			var row = 0;
			for (; row < Size && Read(ref cancel) == 0; row++)
			{
				StressTestApp.GenerateMandelbrotRow(work, row, workReal, workImaginary, workSpan);
				Interlocked.Exchange(ref rows, row + 1);
				if (timed && Platform.TryGetUptime(out var now) && now >= start && now - start <= int.MaxValue)
					Interlocked.Exchange(ref elapsedTenths, (int)(now - start));
			}
			Interlocked.Exchange(ref state, row == Size && Read(ref cancel) == 0 ? 2 : 0);
		}
	}
}
