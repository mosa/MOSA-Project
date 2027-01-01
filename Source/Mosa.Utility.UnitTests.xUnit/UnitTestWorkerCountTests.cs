// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestWorkerCountTests
{
	[Fact]
	public void DefaultUsesAvailableProcessorsUpToEight()
	{
		var settings = new MosaSettings();
		var expected = Math.Min(Environment.ProcessorCount, 8);
		Assert.Equal("0", settings.UnitTestWorkers);
		Assert.Equal(expected, UnitTestEngine.ResolveWorkerCount(settings.UnitTestWorkers));
	}

	[Fact]
	public void ZeroAndAutoUseAvailableProcessorsUpToEight()
	{
		var expected = Math.Min(Environment.ProcessorCount, 8);
		Assert.Equal(expected, UnitTestEngine.ResolveWorkerCount("0"));
		Assert.Equal(expected, UnitTestEngine.ResolveWorkerCount("auto"));
		Assert.Equal(expected, UnitTestEngine.ResolveWorkerCount("AUTO"));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(999)]
	public void FewerThanMinimumTestsUsesOneWorker(int testCount)
	{
		Assert.Equal(1, UnitTestEngine.ResolveWorkerCount("auto", testCount));
	}

	[Theory]
	[InlineData(1000, 1)]
	[InlineData(1999, 1)]
	[InlineData(2000, 2)]
	[InlineData(9999, 9)]
	public void WorkloadSizeLimitsWorkersToAboutOneThousandTestsEach(int testCount, int maximumExpectedWorkers)
	{
		Assert.Equal(Math.Min(UnitTestEngine.ResolveWorkerCount("auto"), maximumExpectedWorkers), UnitTestEngine.ResolveWorkerCount("auto", testCount));
	}

	[Theory]
	[InlineData("auto")]
	[InlineData("0")]
	[InlineData("00")]
	public void AutomaticWorkersUseSharedLimitForLargeWorkloads(string value)
	{
		Assert.Equal(Math.Min(Environment.ProcessorCount, 8), UnitTestEngine.ResolveWorkerCount(value, 10000));
		Assert.Equal(1, UnitTestEngine.ResolveWorkerCount(value, 999));
	}

	[Fact]
	public void ExplicitWorkersCanExceedAutomaticCap()
	{
		var count = Environment.ProcessorCount;

		Assert.Equal(count, UnitTestEngine.ResolveWorkerCount(count.ToString(), count * 1000));
	}

	[Fact]
	public void ExplicitCountIsParsedFromArguments()
	{
		var settings = new MosaSettings();
		settings.LoadArguments(["-test-workers", Environment.ProcessorCount.ToString()]);
		Assert.Equal(Environment.ProcessorCount, UnitTestEngine.ResolveWorkerCount(settings.UnitTestWorkers));
	}

	[Theory]
	[InlineData("")]
	[InlineData("-1")]
	[InlineData("many")]
	public void InvalidCountsAreRejected(string count)
	{
		Assert.Throws<ArgumentException>(() => UnitTestEngine.ResolveWorkerCount(count));
	}

	[Fact]
	public void MoreWorkersThanProcessorsAreRejected()
	{
		Assert.Throws<ArgumentException>(() => UnitTestEngine.ResolveWorkerCount((Environment.ProcessorCount + 1).ToString()));
	}
}
