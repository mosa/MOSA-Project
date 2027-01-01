// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class NovaBenchmarkTests
{
	[Fact]
	public void NamedResultsSummarizeMeasuredBestMeanAndWorstInMilliseconds()
	{
		var result = new BenchmarkResult("Text write: 100 lines");
		result.Add(3000);
		result.Add(1000);
		result.Add(2000);
		Assert.Equal("Text write: 100 lines", result.Name);
		Assert.Equal(3, result.Samples);
		Assert.Equal(1000UL, result.Best);
		Assert.Equal(2000UL, result.Average);
		Assert.Equal(3000UL, result.Worst);
		Assert.Equal("  Best 1.000  Avg 2.000  Worst 3.000 ms", result.Summary(1000000));
	}

	[Fact]
	public void FractionalMillisecondsRetainThreePlacesAndZeroSamplesAreNotSuccess()
	{
		var result = new BenchmarkResult("Draw");
		Assert.Throws<InvalidOperationException>(() => result.Summary(1000));
		result.Add(1);
		result.Add(2);
		result.Add(3);
		Assert.Equal("  Best 0.001  Avg 0.002  Worst 0.003 ms", result.Summary(1000000));
		Assert.Throws<InvalidOperationException>(() => result.Summary(0));
	}
}
