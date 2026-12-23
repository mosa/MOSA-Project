// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class X64PageMappingVerifierTests
{
	[Theory]
	[InlineData(0x00007FFFFFFFFFFFUL, false, true)]
	[InlineData(0xFFFF800000000000UL, false, true)]
	[InlineData(0x0000800000000000UL, false, false)]
	[InlineData(0xFFFF7FFFFFFFFFFFUL, false, false)]
	[InlineData(0x00FFFFFFFFFFFFFFUL, true, true)]
	[InlineData(0xFF00000000000000UL, true, true)]
	[InlineData(0x0100000000000000UL, true, false)]
	[InlineData(0xFEFFFFFFFFFFFFFFUL, true, false)]
	public void ValidatesCanonicalAddressBoundaries(ulong address, bool fiveLevelPaging, bool expected)
	{
		Assert.Equal(expected, PageMappingVerifier.IsCanonical(address, fiveLevelPaging));
	}

	[Theory]
	[InlineData(0UL, 1, 1UL)]
	[InlineData(511UL, 2, 512UL)]
	[InlineData(512UL, 2, 1024UL)]
	[InlineData(262143UL, 3, 262144UL)]
	[InlineData(262144UL, 3, 524288UL)]
	[InlineData(0x7FFFFFFFFUL, 3, 0x800000000UL)]
	public void SkipsToEndOfMappedLeaf(ulong page, int level, ulong expected)
	{
		Assert.Equal(expected, PageMappingVerifier.NextPageAfterLeaf(page, level));
	}

	[Theory]
	[InlineData(0UL, false)]
	[InlineData(1UL, false)]
	[InlineData(2UL, false)]
	[InlineData(3UL, true)]
	[InlineData(0x8000000000000003UL, true)]
	public void OnlyPresentWritableEntriesAllowWrites(ulong entry, bool expected)
	{
		Assert.Equal(expected, PageMappingVerifier.AllowsWrite(entry));
	}

	[Theory]
	[InlineData(0UL, false)]
	[InlineData(1UL, true)]
	[InlineData(3UL, true)]
	[InlineData(0x8000000000000000UL, false)]
	[InlineData(0x8000000000000001UL, false)]
	[InlineData(0x8000000000000003UL, false)]
	public void OnlyPresentNonNxEntriesAllowExecution(ulong entry, bool expected)
	{
		Assert.Equal(expected, PageMappingVerifier.AllowsExecute(entry));
	}

	[Theory]
	[InlineData(2, false)]
	[InlineData(2, true)]
	[InlineData(3, false)]
	[InlineData(3, true)]
	public void SplitLargePagesPreservesAddressAndLeafAttributes(int level, bool pat)
	{
		const ulong physicalBase = 0x40000000UL;
		const ulong flags = (1UL << 63) | (5UL << 59) | (1UL << 54) | 0x17FUL;
		var entry = physicalBase | flags | (1UL << 7) | (pat ? 1UL << 12 : 0);
		var expectedFlags = flags | (level == 3 ? 1UL << 7 : 0) |
			(pat ? 1UL << (level == 3 ? 12 : 7) : 0);
		var childSize = level == 3 ? 0x200000UL : 0x1000UL;

		for (var index = 0UL; index < 512; index++)
			Assert.Equal(physicalBase + index * childSize | expectedFlags, PageMappingVerifier.SplitChildEntry(entry, level, index));
	}

	[Fact]
	public void SplitParentPreservesUserPermissionWithoutCopyingLeafCacheFlags()
	{
		const ulong table = 0x12345000;
		Assert.Equal(table | 3UL, PageMappingVerifier.SplitParentEntry(table, 0x800000000000109BUL));
		Assert.Equal(table | 7UL, PageMappingVerifier.SplitParentEntry(table, 0x800000000000109FUL));
	}

	public static IEnumerable<object[]> LeafCases()
	{
		for (var level = 1; level <= 3; level++)
			for (var index = 0; index < 8; index++)
				yield return [level, index];
	}

	[Theory]
	[MemberData(nameof(LeafCases))]
	public void AcceptsOnlySelectedUncacheablePatEntry(int level, int index)
	{
		const ulong physicalBase = 0x40000000;
		const ulong offset = 0x123;
		const ulong virtualAddress = 0xFFFF800000000123;
		var entry = physicalBase | 1UL | ((ulong)(index & 3) << 3);
		if (level > 1)
			entry |= 1UL << 7;
		if ((index & 4) != 0)
			entry |= 1UL << (level == 1 ? 7 : 12);
		var pat = 0x0606060606060606UL & ~(0xFFUL << (index * 8));

		Assert.True(PageMappingVerifier.IsUncachedLeaf(entry, level, virtualAddress, physicalBase + offset, pat));
		Assert.False(PageMappingVerifier.IsUncachedLeaf(entry, level, virtualAddress, physicalBase + offset, 0x0606060606060606UL));
		Assert.False(PageMappingVerifier.IsUncachedLeaf(entry, level, virtualAddress, physicalBase + offset, 0x06UL << (index * 8)));
		Assert.False(PageMappingVerifier.IsUncachedLeaf(entry, level, virtualAddress, physicalBase + offset + 1, pat));
		Assert.False(PageMappingVerifier.IsUncachedLeaf(entry & ~1UL, level, virtualAddress, physicalBase + offset, pat));
	}

	[Theory]
	[MemberData(nameof(LeafCases))]
	public void ClassifiesPhysicalAliasesByPageSizeAndPat(int level, int index)
	{
		const ulong physicalBase = 0x40000000UL;
		var pageSize = 1UL << (12 + 9 * (level - 1));
		var entry = physicalBase | 1UL | ((ulong)(index & 3) << 3);
		if (level > 1)
			entry |= 1UL << 7;
		if ((index & 4) != 0)
			entry |= 1UL << (level == 1 ? 7 : 12);
		var pat = 0x0606060606060606UL & ~(0xFFUL << (index * 8));

		Assert.True(PageMappingVerifier.TryClassifyPhysicalLeaf(entry, level, physicalBase + pageSize - 4096, pat, out var aliases, out var uncached));
		Assert.True(aliases);
		Assert.True(uncached);
		Assert.True(PageMappingVerifier.TryClassifyPhysicalLeaf(entry, level, physicalBase + pageSize, pat, out aliases, out _));
		Assert.False(aliases);
		Assert.True(PageMappingVerifier.TryClassifyPhysicalLeaf(entry, level, physicalBase, ulong.MaxValue, out aliases, out uncached));
		Assert.True(aliases);
		Assert.False(uncached);
	}

	[Fact]
	public void RejectsInvalidAliasAuditInputs()
	{
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(1, 0, 0, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(1, 4, 0, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(0, 1, 0, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(1, 2, 0, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(1, 3, 0, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(0x2081, 2, 0, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(0x200081, 3, 0, 0, out _, out _));
		Assert.True(PageMappingVerifier.TryClassifyPhysicalLeaf(0x1081, 2, 0, 0, out _, out _));
		Assert.True(PageMappingVerifier.TryClassifyPhysicalLeaf(0x1081, 3, 0, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(1, 1, 1, 0, out _, out _));
		Assert.False(PageMappingVerifier.TryClassifyPhysicalLeaf(1, 1, 0x0010000000000000UL, 0, out _, out _));
	}

	[Fact]
	public void RejectsUnsupportedLevelsAndNonLeafEntries()
	{
		Assert.False(PageMappingVerifier.IsUncachedLeaf(1, 0, 0, 0, 0));
		Assert.False(PageMappingVerifier.IsUncachedLeaf(1, 4, 0, 0, 0));
		Assert.False(PageMappingVerifier.IsUncachedLeaf(1, 2, 0, 0, 0));
		Assert.False(PageMappingVerifier.IsUncachedLeaf(1, 3, 0, 0, 0));
	}

	[Theory]
	[InlineData(0x2081UL, 2)]
	[InlineData(0x200081UL, 3)]
	public void RejectsMalformedLargePageAsUncachedCandidate(ulong entry, int level)
	{
		Assert.False(PageMappingVerifier.IsUncachedLeaf(entry, level, 0, 0, 0));
	}

	[Fact]
	public void RejectsPhysicalAddressOutsideSupportedRange()
	{
		Assert.False(PageMappingVerifier.IsUncachedLeaf(1, 1, 0, 0x0010000000000000UL, 0));
	}
}
