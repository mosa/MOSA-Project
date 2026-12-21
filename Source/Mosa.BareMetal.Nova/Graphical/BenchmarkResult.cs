// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.BareMetal.Nova.Graphical;

internal sealed class BenchmarkResult
{
	internal readonly string Name;
	internal ulong Best { get; private set; } = ulong.MaxValue;
	internal ulong Worst { get; private set; }
	internal ulong Total { get; private set; }
	internal int Samples { get; private set; }
	internal ulong Average => Samples == 0 ? 0 : Total / (ulong)Samples;

	internal BenchmarkResult(string name) => Name = name;

	internal void Add(ulong ticks)
	{
		Best = Math.Min(Best, ticks);
		Worst = Math.Max(Worst, ticks);
		Total += ticks;
		Samples++;
	}

	internal string Summary(ulong frequency)
	{
		if (frequency == 0 || Samples == 0)
			throw new InvalidOperationException("Benchmark needs a working clock and measured samples.");
		return "  Best " + Milliseconds(Best, frequency) + "  Avg " + Milliseconds(Average, frequency)
			+ "  Worst " + Milliseconds(Worst, frequency) + " ms";
	}

	private static string Milliseconds(ulong ticks, ulong frequency)
	{
		var microseconds = ticks * 1000000 / frequency;
		var fraction = (microseconds % 1000).ToString();
		while (fraction.Length < 3) fraction = "0" + fraction;
		return (microseconds / 1000) + "." + fraction;
	}
}
