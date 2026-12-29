// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.UnitTests;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public sealed class ExpectedTerminationDiscoveryTests
{
	[Fact]
	public void DiscoversExactClrExceptionAndCleanupTraceWithoutSkipping()
	{
		var nested = Assert.Single(Discovery.DiscoverUnitTests("UnhandledTerminationTests.NestedCleanupEscapesUnhandled"));
		var replacement = Assert.Single(Discovery.DiscoverUnitTests("UnhandledTerminationTests.ReplacementExceptionEscapesCleanup"));

		Assert.True(nested.ExpectsTermination);
		Assert.Equal(typeof(InvalidOperationException), nested.ExpectedTerminationException);
		Assert.Equal(0x0000000000020301ul, nested.ExpectedTerminationTrace);
		Assert.False(nested.Skip);
		Assert.True(replacement.ExpectsTermination);
		Assert.Equal(typeof(NotSupportedException), replacement.ExpectedTerminationException);
		Assert.Equal(0x0000000000000201ul, replacement.ExpectedTerminationTrace);
		Assert.False(replacement.Skip);
		Assert.False(TerminationTrace.IsArmed);
	}

	[Theory]
	[InlineData(0ul)]
	[InlineData(0x0000010000000000ul)]
	[InlineData(0x0000000000000100ul)]
	[InlineData(0x0000060504030201ul)]
	public void RejectsInvalidDeclaredTraces(ulong trace)
	{
		Assert.ThrowsAny<ArgumentException>(() => TerminationTrace.ValidateDeclaredTrace(trace));
	}

	[Fact]
	public void ReporterIsOneShotAndOverflowInvalidatesTrace()
	{
		TerminationTrace.ExecuteIsolated(() =>
		{
			TerminationTrace.Arm<InvalidOperationException>(1);
			TerminationTrace.Record(2);
			Assert.True(TerminationTrace.TryBeginReport());
			Assert.False(TerminationTrace.TryBeginReport());
			Assert.False(TerminationTrace.IsArmed);
			TerminationTrace.Reset();

			TerminationTrace.Arm<InvalidOperationException>(0x0102030405ul);
			TerminationTrace.Record(6);
			Assert.True(TerminationTrace.Overflow);
			Assert.False(TerminationTrace.TryBeginReport());
			TerminationTrace.Reset();
		});
	}

	[Fact]
	public void OrdinaryTestsRetainExistingDiscoveryBehavior()
	{
		var tests = Discovery.DiscoverUnitTests("DivideFaultTests.DivideInTry");

		Assert.Equal(2, tests.Count);
		Assert.All(tests, test =>
		{
			Assert.False(test.ExpectsTermination);
			Assert.False(test.Skip);
		});
		Assert.Equal(new object[] { 123, 6 }, tests.Select(test => test.Expected).ToArray());
	}
}
