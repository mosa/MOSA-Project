// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;
using KernelThread = Mosa.Kernel.BareMetal.Thread;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Cooperatively paused stress workers that terminate when the test stops.</summary>
internal sealed class StressTestApp
{
	internal const int MandelbrotSize = 256;
	internal const int MandelbrotIterations = 96;

	// Amortize scheduler overhead while allowing timer preemption between cooperative yields.
	private const int WorkUnitsPerYield = 32;

	private sealed class Worker
	{
		internal int Enabled;
		internal int Batches;
		internal int Checksum;
		internal int RowsCompleted;
		internal int TimingVersion;
		internal int StartTenths = -1;
		internal int EndTenths = -1;
		internal int StopRequested;
		internal KernelThread Thread;
		internal uint[] Memory;
	}

	private static readonly Worker[] workers = { new Worker(), new Worker(), new Worker(), new Worker(), new Worker() };
	private static readonly string[] names = { "Integer mixing", "Prime search", "Memory sweep", "Buffer checksum", "Mandelbrot" };
	private static readonly ThreadStart[] entryPoints = { RunInteger, RunPrimes, RunMemory, RunChecksum, RunMandelbrotWorker };
	private readonly StressRandomCycle cycle = new StressRandomCycle(workers.Length);
	private int width;
	private int height;
	private bool randomCycle;
	private uint lastRandomUpdate;

	internal bool RandomCycleEnabled => randomCycle;

	public void Render(Surface surface, GlyphCache glyphs)
	{
		width = surface.Width;
		height = surface.Height;
		surface.Fill(0, 0, width, height, 0xFF101820);
		Draw(surface, glyphs, 8, 8, "Stress Test Manager", 0xFF80C8FF);
		Button(surface, glyphs, 8, 32, 72, "All on", true);
		Button(surface, glyphs, 88, 32, 72, "All off", false);
		var randomLabel = Platform.GetPerformanceCounterFrequency() == 0 ? "Random: N/A" : randomCycle ? "Random: On" : "Random: Off";
		Button(surface, glyphs, 168, 32, 112, randomLabel, randomCycle);
		Draw(surface, glyphs, 8, 64, "Worker", 0xFF80C8FF);
		Draw(surface, glyphs, 168, 64, "Thread ID", 0xFF80C8FF);
		Draw(surface, glyphs, 256, 64, "Batches", 0xFF80C8FF);
		for (var index = 0; index < workers.Length; index++)
		{
			var worker = workers[index];
			var y = 88 + index * 28;
			Draw(surface, glyphs, 8, y, (index + 1) + ". " + names[index], 0xFFFFFFFF);
			var id = worker.Thread != null ? worker.Thread.ID.ToString() : "-";
			Draw(surface, glyphs, 168, y, id, 0xFFFFFFFF);
			Draw(surface, glyphs, 256, y, Read(ref worker.Batches).ToString(), 0xFFFFFFFF);
			var enabled = Read(ref worker.Enabled) != 0;
			Button(surface, glyphs, Math.Max(344, width - 72), y - 2, 64, enabled ? "On" : "Off", enabled);
		}
		Draw(surface, glyphs, 8, 240, "Mandelbrot last run", 0xFF80C8FF);
		DrawMandelbrotTiming(surface, glyphs, workers[4], 8, 260);
		Draw(surface, glyphs, 8, 328, "1-5: toggle  A: all  O: off  R: random", 0xFF80C8FF);
	}

	public bool Click(int x, int y)
	{
		if (x < 0 || y < 0 || x >= width || y >= height)
			return false;
		if (y >= 32 && y < 56)
		{
			if (x >= 8 && x < 80) SetAll(true);
			else if (x >= 88 && x < 160) SetAll(false);
			else if (x >= 168 && x < 280) SetRandomCycle(!randomCycle);
		}
		for (var index = 0; index < workers.Length; index++)
			if (x >= Math.Max(344, width - 72) && x < Math.Max(344, width - 72) + 64
				&& y >= 86 + index * 28 && y < 110 + index * 28)
				SetManually(index, Read(ref workers[index].Enabled) == 0);
		return false;
	}

	public void KeyPressed(Key key)
	{
		if (key == null) return;
		var character = key.Character;
		if (character >= 'A' && character <= 'Z') character = (char)(character + ('a' - 'A'));
		if (character >= '1' && character <= '5')
			SetManually(character - '1', Read(ref workers[character - '1'].Enabled) == 0);
		else if (character == 'a') SetAll(true);
		else if (character == 'o') SetAll(false);
		else if (character == 'r') SetRandomCycle(!randomCycle);
	}

	internal void Update()
	{
		for (var index = 0; index < workers.Length; index++)
			ReconcileWorker(index);

		if (!randomCycle)
			return;
		var frequency = Platform.GetPerformanceCounterFrequency();
		if (frequency == 0)
			return;
		var now = Platform.ReadPerformanceCounter();
		var elapsed = unchecked(now - lastRandomUpdate) & Platform.GetPerformanceCounterMask();
		if (elapsed < frequency)
			return;
		var seconds = elapsed / frequency;
		lastRandomUpdate = now;
		var changed = cycle.Advance(seconds);
		for (var index = 0; index < workers.Length; index++)
			if ((changed & (1u << index)) != 0)
				SetEnabled(index, Read(ref workers[index].Enabled) == 0);
	}

	internal void Stop()
	{
		SetAll(false);
	}

	private void SetRandomCycle(bool enabled)
	{
		if (enabled && Platform.GetPerformanceCounterFrequency() == 0)
		{
			randomCycle = false;
			Debug.WriteLineM1("W", "nova", "stress.random_timer_unavailable");
			return;
		}

		randomCycle = enabled;
		if (!enabled)
			return;
		lastRandomUpdate = Platform.ReadPerformanceCounter();
		var enabledWorkers = cycle.Start(lastRandomUpdate ^ Scheduler.GetProcessorClockTicks(0) ^ 0x9E3779B9);
		for (var index = 0; index < workers.Length; index++)
			SetEnabled(index, (enabledWorkers & (1u << index)) != 0);
	}

	private void SetAll(bool enabled)
	{
		if (!enabled)
			SetRandomCycle(false);
		for (var index = 0; index < workers.Length; index++)
		{
			SetEnabled(index, enabled);
			if (!enabled && workers[index].Thread != null)
				Interlocked.Exchange(ref workers[index].StopRequested, 1);
		}
	}

	private void SetManually(int index, bool enabled)
	{
		if (!enabled)
			SetRandomCycle(false);
		SetEnabled(index, enabled);
	}

	private static void SetEnabled(int index, bool enabled)
	{
		var worker = workers[index];
		Interlocked.Exchange(ref worker.Enabled, enabled ? 1 : 0);
		ReconcileWorker(index);
		Mosa.Kernel.BareMetal.Debug.WriteLineM1("I", "nova", "stress.worker.updated", "worker", (ulong)(index + 1), "enabled", enabled ? 1UL : 0UL);
	}

	private static void ReconcileWorker(int index)
	{
		var worker = workers[index];
		if (worker.Thread != null && Read(ref worker.StopRequested) != 0)
		{
			if (!Scheduler.TryRecycleThread(worker.Thread))
				return;
			Debug.WriteLineM1("I", "nova", "stress.worker.retired", "worker", (ulong)(index + 1), "thread", worker.Thread.ID);
			worker.Thread = null;
			worker.Memory = null;
			Interlocked.Exchange(ref worker.StopRequested, 0);
		}

		if (worker.Thread == null && Read(ref worker.Enabled) != 0)
		{
			worker.Memory = new uint[65536];
			worker.Thread = Scheduler.CreateRecyclableThread(entryPoints[index], names[index], SchedulerPriority.Low);
		}
	}

	private static int Read(ref int value) => Interlocked.CompareExchange(ref value, 0, 0);
	private static void RunInteger() => Run(0);
	private static void RunPrimes() => Run(1);
	private static void RunMemory() => Run(2);
	private static void RunChecksum() => Run(3);
	private static void RunMandelbrotWorker() => RunMandelbrot(4);

	private static void DrawMandelbrotTiming(Surface surface, GlyphCache glyphs, Worker worker, int x, int y)
	{
		var version = Read(ref worker.TimingVersion);
		var start = Read(ref worker.StartTenths);
		var end = Read(ref worker.EndTenths);
		if ((version & 1) != 0 || version != Read(ref worker.TimingVersion))
			start = end = -1;
		Draw(surface, glyphs, x, y, "Start " + FormatUptime(start), 0xFFFFFFFF);
		Draw(surface, glyphs, x, y + 20, "End   " + FormatUptime(end), 0xFFFFFFFF);
		Draw(surface, glyphs, x, y + 40, "Last run", 0xFFE0E0E0);
	}

	internal static void DrawMandelbrot(Surface surface, uint[] values, int completedRows, int x, int y, int size = 96)
	{
		for (var row = 0; row < size && y + row < surface.Height; row++)
		{
			var sourceRow = row * MandelbrotSize / size;
			for (var column = 0; column < size && x + column < surface.Width; column++)
			{
				var value = values != null && sourceRow < completedRows ? values[sourceRow * MandelbrotSize + column * MandelbrotSize / size] : 0;
				var shade = value == 0 || value >= MandelbrotIterations ? 0u : Math.Min(255u, value * 16);
				surface.SetPixel(x + column, y + row, 0xFF000000 | (shade << 16) | (shade << 8) | (shade == 0 ? 0u : 255u));
			}
		}
	}

	internal static string FormatUptime(int tenths) => tenths < 0 ? "--" : (tenths / 10) + "." + (tenths % 10) + "s";

	private static int GetUptimeTenths() => Platform.TryGetUptime(out var tenths) && tenths <= int.MaxValue ? (int)tenths : -1;

	private static void RunMandelbrot(int index)
	{
		var worker = workers[index];
		for (;;)
		{
			if (Read(ref worker.StopRequested) != 0)
				return;
			if (Read(ref worker.Enabled) == 0)
			{
				Scheduler.IdleForStatistics();
				continue;
			}
			var started = GetUptimeTenths();
			Interlocked.Exchange(ref worker.RowsCompleted, 0);
			var row = 0;
			for (; row < MandelbrotSize && Read(ref worker.Enabled) != 0 && Read(ref worker.StopRequested) == 0; row++)
			{
				GenerateMandelbrotRow(worker.Memory, row);
				Interlocked.Exchange(ref worker.RowsCompleted, row + 1);
				if ((row + 1) % WorkUnitsPerYield == 0)
					Platform.Scheduler.Yield();
			}

			if (row != MandelbrotSize)
				continue;
			var finished = GetUptimeTenths();
			Interlocked.Increment(ref worker.TimingVersion);
			Interlocked.Exchange(ref worker.StartTenths, started);
			Interlocked.Exchange(ref worker.EndTenths, finished);
			Interlocked.Increment(ref worker.TimingVersion);
			Interlocked.Increment(ref worker.Batches);
		}
	}

	internal static void GenerateMandelbrotRow(uint[] buffer, int row) => GenerateMandelbrotRow(buffer, row, -2.0, -1.5, 3.0);

	internal static void GenerateMandelbrotRow(uint[] buffer, int row, double originReal, double originImaginary, double span)
	{
		var imaginary = originImaginary + span * row / MandelbrotSize;
		for (var column = 0; column < MandelbrotSize; column++)
		{
			var real = originReal + span * column / MandelbrotSize;
			double x = 0, y = 0;
			var iteration = 0;
			while (iteration < MandelbrotIterations && x * x + y * y <= 4.0)
			{
				var nextX = x * x - y * y + real;
				y = 2.0 * x * y + imaginary;
				x = nextX;
				iteration++;
			}
			buffer[row * MandelbrotSize + column] = (uint)iteration;
		}
	}

	private static void Run(int index)
	{
		var worker = workers[index];
		uint value = 1;
		for (;;)
		{
			if (Read(ref worker.StopRequested) != 0)
				return;
			if (Read(ref worker.Enabled) == 0)
			{
				Scheduler.IdleForStatistics();
				continue;
			}
			switch (index)
			{
				case 0:
					for (var i = 0; i < 32768; i++)
						value = unchecked((value ^ (value >> 13)) * 1664525 + 1013904223);
					break;
				case 1:
					for (var candidate = 2; candidate < 2048; candidate++)
					{
						var prime = true;
						for (var divisor = 2; divisor * divisor <= candidate; divisor++)
							if (candidate % divisor == 0) { prime = false; break; }
						if (prime) value = unchecked(value + (uint)candidate);
					}
					break;
				case 2:
					for (var i = 0; i < worker.Memory.Length; i++)
						worker.Memory[i] = unchecked(worker.Memory[i] + (uint)i + value);
					value++;
					break;
				case 3:
					for (var i = 0; i < worker.Memory.Length; i++)
					{
						worker.Memory[i] = unchecked((uint)i * 2654435761);
						value = unchecked((value << 5) ^ (value >> 27) ^ worker.Memory[i]);
					}
					break;
			}
			Interlocked.Exchange(ref worker.Checksum, unchecked((int)value));
			if (Interlocked.Increment(ref worker.Batches) % WorkUnitsPerYield == 0)
				Platform.Scheduler.Yield();
		}
	}

	private static void Button(Surface surface, GlyphCache glyphs, int x, int y, int width, string text, bool on)
	{
		surface.Fill(x, y, width, 24, on ? 0xFF305E48 : 0xFF26394D);
		Draw(surface, glyphs, x + 8, y + 4, text, 0xFFFFFFFF);
	}

	private static void Draw(Surface surface, GlyphCache glyphs, int x, int y, string text, uint color) =>
		BitmapText.Draw(surface, glyphs, text, x, y, color, new Rectangle(0, 0, surface.Width, surface.Height));
}
