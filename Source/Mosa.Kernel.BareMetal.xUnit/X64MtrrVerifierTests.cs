// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class X64MtrrVerifierTests
{
	[Theory]
	[InlineData(0x756E6547UL, 0x49656E69UL, 0x6C65746EUL, 0xFFFFFUL, false)]
	[InlineData(0x756E6547UL, 0x49656E69UL, 0x6C65746EUL, 0x100000000UL, true)]
	[InlineData(0x68747541UL, 0x69746E65UL, 0x444D4163UL, 0xFFFFFUL, false)]
	[InlineData(0x68747541UL, 0x69746E65UL, 0x444D4163UL, 0x100000UL, true)]
	[InlineData(0x68747541UL, 0x69746E65UL, 0x444D4163UL, 0xFFFFFFFFUL, true)]
	[InlineData(0x68747541UL, 0x69746E65UL, 0x444D4163UL, 0x100000000UL, false)]
	[InlineData(0UL, 0UL, 0UL, 0xFEC00000UL, false)]
	public void SupportsOnlyVerifiedVendorsAndAddressRanges(ulong vendorB, ulong vendorD, ulong vendorC, ulong address, bool expected)
	{
		Assert.Equal(expected, MtrrVerifier.SupportsInspection(vendorB, vendorD, vendorC, address));
	}

	[Theory]
	[InlineData(0xFEC00000UL, true)]
	[InlineData(0xFEDFFFFFUL, true)]
	[InlineData(0xFEBFFFFFUL, false)]
	[InlineData(0xFEE00000UL, false)]
	public void MatchesVariableRangeBoundaries(ulong address, bool expected)
	{
		Assert.True(MtrrVerifier.TryMatchVariableRange(0xFEC00006UL, 0xFFFFFE00800UL, 44, address, out var matches, out var type));
		Assert.Equal(expected, matches);
		Assert.Equal(6, type);
	}

	[Fact]
	public void IgnoresDisabledRangesButRejectsMalformedEnabledRanges()
	{
		Assert.True(MtrrVerifier.TryMatchVariableRange(ulong.MaxValue, 0, 36, 0xFEE00000, out var matches, out _));
		Assert.False(matches);
		Assert.False(MtrrVerifier.TryMatchVariableRange(0xFEC00002, 0xFFFE00800, 36, 0, out _, out _));
		Assert.False(MtrrVerifier.TryMatchVariableRange(0xFED00006, 0xFFFE00800, 36, 0, out _, out _));
		Assert.False(MtrrVerifier.TryMatchVariableRange(0xFEC00006, 0xFFFD00800, 36, 0, out _, out _));
		Assert.False(MtrrVerifier.TryMatchVariableRange(0xFEC00106, 0xFFFE00800, 36, 0, out _, out _));
		Assert.False(MtrrVerifier.TryMatchVariableRange(0xFEC00006, 0xFFFE00A00, 36, 0, out _, out _));
		Assert.False(MtrrVerifier.TryMatchVariableRange(0, 0, 31, 0, out _, out _));
		Assert.False(MtrrVerifier.TryMatchVariableRange(0, 0, 53, 0, out _, out _));
		Assert.False(MtrrVerifier.TryMatchVariableRange(0, 0, 36, 1UL << 36, out _, out _));
	}

	[Theory]
	[InlineData(0U, 6, true, 6)]
	[InlineData(1U << 1, 6, true, 1)]
	[InlineData(1U << 5, 6, true, 5)]
	[InlineData((1U << 4) | (1U << 6), 6, true, 4)]
	[InlineData((1U << 1) | (1U << 5) | 1U, 6, true, 0)]
	[InlineData((1U << 1) | (1U << 6), 6, false, 0)]
	[InlineData(1U << 2, 6, false, 0)]
	[InlineData(0U, 2, false, 0)]
	public void ResolvesMatchingRangeTypes(uint matches, byte defaultType, bool valid, byte expected)
	{
		Assert.Equal(valid, MtrrVerifier.TryResolveTypes(matches, defaultType, out var type));
		Assert.Equal(expected, type);
	}

	[Theory]
	[InlineData(0, 0x0000010500070406UL, 2U, 2U, true)]
	[InlineData(0, 0x0000010500070406UL, 2U, 0U, true)]
	[InlineData(6, 0x0000010500070406UL, 2U, 0U, false)]
	[InlineData(0, 0x0000010500070406UL, 0U, 0U, false)]
	[InlineData(0, 0x0000010500070406UL, 1U, 2U, false)]
	[InlineData(0, 0x0000010500020406UL, 2U, 2U, false)]
	[InlineData(0, 0x8000010500070406UL, 2U, 2U, false)]
	[InlineData(7, 0x0000010500070406UL, 2U, 2U, false)]
	public void ProvesUncachedAliasesOnlyForConservativeValidSnapshots(byte mtrrType, ulong pat, uint aliases, uint conflicts, bool expected)
	{
		Assert.Equal(expected, MtrrVerifier.AreAliasesDefinitelyUncached(mtrrType, pat, aliases, conflicts));
	}
}
