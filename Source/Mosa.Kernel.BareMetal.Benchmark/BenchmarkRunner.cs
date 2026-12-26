// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Mosa.Kernel.BareMetal.Benchmark;

public static class BenchmarkRunner
{
	private static int sink;

	public static void RunAll(Func<uint> readTicks, Action<string> writeLine, int warmups = 2, int samples = 5, uint minimumTicks = 100)
	{
		if (readTicks == null)
			throw new ArgumentNullException(nameof(readTicks));
		if (writeLine == null)
			throw new ArgumentNullException(nameof(writeLine));
		if (warmups < 1)
			throw new ArgumentOutOfRangeException(nameof(warmups));
		if (samples < 1)
			throw new ArgumentOutOfRangeException(nameof(samples));
		if (minimumTicks == 0 || minimumTicks > 1000000)
			throw new ArgumentOutOfRangeException(nameof(minimumTicks));

		var workloads = new BenchmarkWorkloads();

		writeLine("M1 I bench config warmups=" + warmups + " samples=" + samples + " minimum_ticks=" + minimumTicks);

		for (var benchmark = 0; benchmark < BenchmarkWorkloads.Count; benchmark++)
		{
			for (var warmup = 0; warmup < warmups; warmup++)
				Validate(benchmark, 1, workloads.Execute(benchmark));

			var operations = 1;
			while (true)
			{
				var ticks = Measure(workloads, benchmark, operations, readTicks, out var checksum);
				Validate(benchmark, operations, checksum);
				if (ticks >= minimumTicks)
					break;
				if (operations == 1024)
					throw new InvalidOperationException("Benchmark clock stalled or resolution too low: " + BenchmarkWorkloads.GetName(benchmark));
				operations *= 2;
			}

			var minimum = uint.MaxValue;
			var maximum = 0u;
			var total = 0ul;
			for (var sample = 0; sample < samples; sample++)
			{
				var ticks = Measure(workloads, benchmark, operations, readTicks, out var checksum);
				Validate(benchmark, operations, checksum);
				if (ticks == 0)
					throw new InvalidOperationException("Benchmark sample has zero elapsed ticks.");
				if (ticks < minimum)
					minimum = ticks;
				if (ticks > maximum)
					maximum = ticks;
				total += ticks;
				writeLine("M1 I bench sample name=\"" + BenchmarkWorkloads.GetName(benchmark) + "\" sample=" + sample + " ops=" + operations + " ticks=" + ticks + " checksum=" + checksum);
			}

			writeLine("M1 I bench summary name=\"" + BenchmarkWorkloads.GetName(benchmark) + "\" ops=" + operations + " min=" + minimum + " max=" + maximum + " total=" + total + " samples=" + samples + " unit=ticks");
		}

		writeLine("M1 I bench completed result=pass");
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint Measure(BenchmarkWorkloads workloads, int benchmark, int operations, Func<uint> readTicks, out uint checksum)
	{
		checksum = 0;
		var start = readTicks();
		for (var operation = 0; operation < operations; operation++)
			checksum = unchecked(checksum + workloads.Execute(benchmark));
		var elapsed = unchecked(readTicks() - start);
		Interlocked.Exchange(ref sink, unchecked((int)checksum));
		return elapsed;
	}

	private static void Validate(int benchmark, int operations, uint checksum)
	{
		var expected = unchecked(BenchmarkWorkloads.GetExpectedChecksum(benchmark) * (uint)operations);
		if (checksum != expected)
			throw new InvalidOperationException("Benchmark checksum mismatch: " + BenchmarkWorkloads.GetName(benchmark) + ",expected=" + expected + ",actual=" + checksum);
	}
}
