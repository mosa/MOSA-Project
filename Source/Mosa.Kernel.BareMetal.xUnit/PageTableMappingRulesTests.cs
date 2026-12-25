// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x86;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class PageTableMappingRulesTests
{
	[Theory]
	[InlineData(0u, false)]
	[InlineData(1u, true)]
	[InlineData(2u, true)]
	[InlineData(0xFFFFF000u, true)]
	public void NonzeroNonPresentEntriesRemainOccupied(uint entry, bool expected)
		=> Assert.Equal(expected, PageTableMappingRules.IsOccupiedPageEntry(entry));

	[Theory]
	[InlineData(0u, false)]
	[InlineData(2u, false)]
	[InlineData(1u, true)]
	[InlineData(3u, true)]
	public void PageDirectoryPresenceUsesPresentBit(uint entry, bool expected)
		=> Assert.Equal(expected, PageTableMappingRules.IsPresentPageDirectoryEntry(entry));
}
