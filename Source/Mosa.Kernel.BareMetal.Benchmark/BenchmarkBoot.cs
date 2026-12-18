// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Kernel.BareMetal.Benchmark;

public sealed class BenchmarkBoot
{
	private readonly Func<uint> readCounter;
	private readonly uint mask;
	private uint previousCounter;
	private uint ticks;

	private BenchmarkBoot(Func<uint> readCounter, uint mask)
	{
		this.readCounter = readCounter;
		this.mask = mask;
		previousCounter = readCounter();
	}

	public static void Run(bool outputEnabled, uint frequency, uint counterMask, Func<uint> readCounter, Action<string> writeLine)
	{
		if (!outputEnabled)
			return;
		if (writeLine == null)
			throw new ArgumentNullException(nameof(writeLine));
		if (frequency == 0 || counterMask == 0)
		{
			writeLine("BENCHMARKS,SKIP,performance timer unavailable");
			return;
		}
		if (readCounter == null)
			throw new ArgumentNullException(nameof(readCounter));
		if (frequency < 10 || frequency > 10000000)
			throw new ArgumentOutOfRangeException(nameof(frequency));
		if (counterMask != 0xFFFFFFu && counterMask != uint.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(counterMask));

		var clock = new BenchmarkBoot(readCounter, counterMask);
		var ready = false;
		for (var attempt = 0; attempt < 1000000; attempt++)
		{
			if (clock.ReadTicks() != 0)
			{
				ready = true;
				break;
			}
		}
		if (!ready)
			throw new InvalidOperationException("Benchmark performance timer did not advance.");

		writeLine("BENCHMARKS,CLOCK,frequency=" + frequency + ",counter_mask=" + counterMask);
		BenchmarkRunner.RunAll(clock.ReadTicks, writeLine, minimumTicks: (frequency + 9) / 10);
	}

	private uint ReadTicks()
	{
		var counter = readCounter();
		var delta = unchecked(counter - previousCounter) & mask;
		ticks = unchecked(ticks + delta);
		previousCounter = counter;
		return ticks;
	}
}
