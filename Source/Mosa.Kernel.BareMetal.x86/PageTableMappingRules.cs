// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// Allocation-free paging decisions shared by the x86 page-table implementation and tests.
/// </summary>
internal static class PageTableMappingRules
{
	public const uint Present = 1;

	public static bool IsOccupiedPageEntry(uint entry) => entry != 0;

	public static bool IsPresentPageDirectoryEntry(uint entry) => (entry & Present) != 0;
}
