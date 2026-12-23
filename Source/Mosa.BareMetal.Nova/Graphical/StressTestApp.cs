// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Four reusable, cooperatively paused scheduler workers; closing the app stops their work.</summary>
internal sealed class StressTestApp
{
	private sealed class Worker
	{
		internal int Enabled;
		internal int Batches;
		internal int Checksum;
		internal uint Slot;
		internal bool Created;
		internal uint[] Memory;
	}

	private static readonly Worker[] workers = { new Worker(), new Worker(), new Worker(), new Worker() };
	private static readonly string[] names = { "Integer mixing", "Prime search", "Memory sweep", "Buffer checksum" };
	private static readonly ThreadStart[] entryPoints = { RunInteger, RunPrimes, RunMemory, RunChecksum };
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
		Button(surface, glyphs, 168, 32, 112, randomCycle ? "Random: On" : "Random: Off", randomCycle);
		Draw(surface, glyphs, 8, 64, "Worker", 0xFF80C8FF);
		Draw(surface, glyphs, 168, 64, "Thread ID", 0xFF80C8FF);
		Draw(surface, glyphs, 256, 64, "Batches", 0xFF80C8FF);
		for (var index = 0; index < workers.Length; index++)
		{
			var worker = workers[index];
			var y = 88 + index * 28;
			Draw(surface, glyphs, 8, y, (index + 1) + ". " + names[index], 0xFFFFFFFF);
			var id = worker.Created && Scheduler.TryGetThread(worker.Slot, out var thread) ? thread.ID.ToString() : "-";
			Draw(surface, glyphs, 168, y, id, 0xFFFFFFFF);
			Draw(surface, glyphs, 256, y, Read(ref worker.Batches).ToString(), 0xFFFFFFFF);
			var enabled = Read(ref worker.Enabled) != 0;
			Button(surface, glyphs, Math.Max(344, width - 72), y - 2, 64, enabled ? "On" : "Off", enabled);
		}
		Draw(surface, glyphs, 8, 208, "1-4: toggle worker  A: all on  O: all off", 0xFF80C8FF);
		Draw(surface, glyphs, 8, 228, "R: random per-worker cycling (1-5 sec).", 0xFFFFFFFF);
		Draw(surface, glyphs, 8, 248, "Off pauses work; close turns all off.", 0xFFFFFFFF);
		Draw(surface, glyphs, 8, 268, "Watch CPU, thread IDs and time in Threads.", 0xFFFFFFFF);
	}

	public void Click(int x, int y)
	{
		if (x < 0 || y < 0 || x >= width || y >= height)
			return;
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
	}

	public void KeyPressed(Key key)
	{
		if (key == null) return;
		var character = key.Character;
		if (character >= 'A' && character <= 'Z') character = (char)(character + ('a' - 'A'));
		if (character >= '1' && character <= '4')
			SetManually(character - '1', Read(ref workers[character - '1'].Enabled) == 0);
		else if (character == 'a') SetAll(true);
		else if (character == 'o') SetAll(false);
		else if (character == 'r') SetRandomCycle(!randomCycle);
	}

	internal void Update()
	{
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
			SetEnabled(index, enabled);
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
		if (enabled && !worker.Created)
		{
			worker.Memory = new uint[65536];
			worker.Slot = Scheduler.CreateThread(entryPoints[index], names[index]);
			worker.Created = true;
		}
		Interlocked.Exchange(ref worker.Enabled, enabled ? 1 : 0);
		Debug.WriteLine("Nova stress worker=" + (index + 1) + " enabled=" + (enabled ? 1 : 0));
	}

	private static int Read(ref int value) => Interlocked.CompareExchange(ref value, 0, 0);
	private static void RunInteger() => Run(0);
	private static void RunPrimes() => Run(1);
	private static void RunMemory() => Run(2);
	private static void RunChecksum() => Run(3);

	private static void Run(int index)
	{
		var worker = workers[index];
		uint value = 1;
		for (;;)
		{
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
			Interlocked.Increment(ref worker.Batches);
			// Timer preemption gives the desktop a slice; check pause between bounded batches.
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
