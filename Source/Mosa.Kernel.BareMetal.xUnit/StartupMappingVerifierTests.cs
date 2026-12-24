// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x86;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class StartupMappingVerifierTests
{
	private static readonly Pointer Directory = new(0x1000);
	private static readonly Pointer Tables = new(0x2000);

	private static void SetUp()
	{
		Pointer.Memory = new byte[0x410000];
	}

	[Theory]
	[InlineData(0x80000000u, 0x1000u, 0u, 0x1000u, true)]
	[InlineData(0x80000000u, 0x1018u, 0x600u, 0x1000u, true)]
	[InlineData(0u, 0x1000u, 0u, 0x1000u, false)]
	[InlineData(0x80000000u, 0x1000u, 0x20u, 0x1000u, false)]
	[InlineData(0x80000000u, 0x2000u, 0u, 0x1000u, false)]
	[InlineData(0x80000000u, 0x1000u, 0u, 0x1001u, false)]
	[InlineData(0x80000000u, 0u, 0u, 0u, false)]
	public void ValidatesPagingMode(uint cr0, uint cr3, uint cr4, uint directory, bool expected)
	{
		Assert.Equal(expected, StartupMappingVerifier.IsSupportedPagingMode(cr0, cr3, cr4, directory));
	}

	private static void Map(uint address)
	{
		var page = address & 0xFFFFF000u;
		var index = page >> 22;
		Directory.Store32(index << 2, 0x2000u + index * 4096u | 3u);
		Tables.Store32(page >> 10, page | 3u);
	}

	[Theory]
	[InlineData(0x1003u, 4096u, 0x0000u, false)]
	[InlineData(0x1003u, 4096u, 0x1000u, true)]
	[InlineData(0x1003u, 4096u, 0x2000u, true)]
	[InlineData(0x1003u, 4096u, 0x3000u, false)]
	[InlineData(0x1000u, 4096u, 0x2000u, false)]
	[InlineData(0x1000u, 0u, 0x1000u, false)]
	[InlineData(0xFFFFFFFFu, 1u, 0xFFFFF000u, true)]
	public void FindsPagesOverlappingProtectedResources(uint start, uint size, uint page, bool expected)
	{
		Assert.Equal(expected, StartupMappingVerifier.ContainsPage(start, size, page));
	}

	[Theory]
	[InlineData(0x3000u, 0x3000u, true, false)]
	[InlineData(0x3000u, 0x4000u, true, true)]
	[InlineData(0x3000u, 0x3000u, false, true)]
	[InlineData(0x8000u, 0x3000u, true, true)]
	[InlineData(0x8000u, 0x3000u, false, false)]
	[InlineData(0x8000u, 0x9000u, true, false)]
	public void RejectsConflictingMappingsOfProtectedMemory(uint virtualPage, uint physicalPage, bool present, bool expected)
	{
		Assert.Equal(expected, StartupMappingVerifier.IsProtectedMappingConflict(0x2000, 8192, virtualPage, physicalPage, present));
	}

	[Fact]
	public void ScratchPageRequiresUnmappedPageAndCorrectWritablePageTable()
	{
		SetUp();
		Map(0x400000);
		Tables.Store32(0x400000u >> 10, 0);
		Assert.True(StartupMappingVerifier.IsAvailableScratchPage(Directory, Tables, 0x400000));
		Assert.False(StartupMappingVerifier.IsAvailableScratchPage(Directory, Tables, 0x400001));
		Tables.Store32(0x400000u >> 10, 0x500003);
		Assert.False(StartupMappingVerifier.IsAvailableScratchPage(Directory, Tables, 0x400000));
		Tables.Store32(0x400000u >> 10, 0);
		Directory.Store32(4, 0x3001);
		Assert.False(StartupMappingVerifier.IsAvailableScratchPage(Directory, Tables, 0x400000));
		Directory.Store32(4, 0x4003);
		Assert.False(StartupMappingVerifier.IsAvailableScratchPage(Directory, Tables, 0x400000));
	}

	[Theory]
	[InlineData(0x2003u, 4096u, 0x1000u, 1u, false)]
	[InlineData(0x2003u, 4096u, 0x1000u, 2u, true)]
	[InlineData(0x2003u, 4096u, 0x2000u, 1u, true)]
	[InlineData(0x2003u, 4096u, 0x3000u, 1u, true)]
	[InlineData(0x2003u, 4096u, 0x4000u, 1u, false)]
	[InlineData(0x2000u, 4096u, 0x3000u, 1u, false)]
	[InlineData(0u, 4096u, 0u, 1u, false)]
	[InlineData(0x2000u, 0u, 0x2000u, 1u, false)]
	[InlineData(0x2000u, 4096u, 0x2000u, 0u, false)]
	[InlineData(0xFFFFFFFFu, 1u, 0xFFFFF000u, 1u, true)]
	[InlineData(0xFFFFF000u, 4096u, 0x1000u, 0xFFFFFFFFu, true)]
	public void FindsProtectedResourcesOverlappingFrameRelease(uint start, uint size, uint frame, uint count, bool expected)
	{
		Assert.Equal(expected, StartupMappingVerifier.OverlapsFrames(start, size, frame, count));
	}

	[Theory]
	[InlineData(0x9000u)]
	[InlineData(0xA000u)]
	[InlineData(0xB000u)]
	[InlineData(0x1000u)]
	[InlineData(0x2000u)]
	public void RejectsPresentAliasesOfStartupResources(uint physical)
	{
		SetUp();
		Map(0x800000);
		Tables.Store32(0x800000u >> 10, physical | 3u);
		Assert.False(StartupMappingVerifier.HasNoStartupAliases(Directory, Tables, 0x9000, 0xA010, 0xB010));
	}

	[Fact]
	public void IgnoresNonPresentAndUnrelatedAliases()
	{
		SetUp();
		Map(0x800000);
		Tables.Store32(0x800000u >> 10, 0x9002u);
		Map(0x801000);
		Tables.Store32(0x801000u >> 10, 0x10000003u);
		Assert.True(StartupMappingVerifier.HasNoStartupAliases(Directory, Tables, 0x9000, 0xA010, 0xB010));
	}

	[Theory]
	[InlineData(0x00003083u)]
	[InlineData(0x00003001u)]
	[InlineData(0x00004003u)]
	public void RejectsUnsupportedPageDirectoryEntriesDuringAliasScan(uint entry)
	{
		SetUp();
		Map(0x400000);
		Directory.Store32(4, entry);
		Assert.False(StartupMappingVerifier.HasNoStartupAliases(Directory, Tables, 0x9000, 0xA010, 0xB010));
	}

	[Theory]
	[InlineData(0x2003u, 0x9003u, 0x80000000u, 0x1000u, 0u, true)]
	[InlineData(0x2027u, 0x9063u, 0x80000000u, 0x1018u, 0u, true)]
	[InlineData(0x200Bu, 0x9003u, 0x80000000u, 0x1000u, 0u, false)]
	[InlineData(0x2013u, 0x9003u, 0x80000000u, 0x1000u, 0u, false)]
	[InlineData(0x2083u, 0x9003u, 0x80000000u, 0x1000u, 0u, false)]
	[InlineData(0x2003u, 0x9007u, 0x80000000u, 0x1000u, 0u, false)]
	[InlineData(0x2003u, 0x900Bu, 0x80000000u, 0x1000u, 0u, false)]
	[InlineData(0x2003u, 0x9013u, 0x80000000u, 0x1000u, 0u, false)]
	[InlineData(0x2003u, 0x9083u, 0x80000000u, 0x1000u, 0u, false)]
	[InlineData(0x2003u, 0x9003u, 0u, 0x1000u, 0u, false)]
	[InlineData(0x2003u, 0x9003u, 0x80000000u, 0x2000u, 0u, false)]
	[InlineData(0x2003u, 0x9003u, 0x80000000u, 0x1000u, 0x20u, false)]
	public void VerifiesTrampolineMappingAndPagingMode(uint directoryEntry, uint pageEntry, uint cr0, uint cr3, uint cr4, bool expected)
	{
		SetUp();
		Directory.Store32(0, directoryEntry);
		Tables.Store32(0x9000u >> 10, pageEntry);
		Assert.Equal(expected, StartupMappingVerifier.IsTrampolineMappingVerified(Directory, Tables, 0x9000, cr0, cr3, cr4));
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(0x9001u)]
	public void RejectsInvalidTrampolinePage(uint page)
	{
		SetUp();
		Assert.False(StartupMappingVerifier.IsTrampolineMappingVerified(Directory, Tables, page, 0x80000000u, 0x1000u, 0));
	}

	[Fact]
	public void VerifiesAllPagesAcrossDirectoryBoundary()
	{
		SetUp();
		Map(0x3FF000);
		Map(0x400000);
		Assert.True(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0x3FFFF0, 32));
		Tables.Store32(0x400000u >> 10, 0);
		Assert.False(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0x3FFFF0, 32));
	}

	[Fact]
	public void VerifiesEveryPageOfPageTableAllocation()
	{
		SetUp();
		for (var index = 0u; index < 1024; index++)
			Map(0x2000u + index * 4096u);

		Assert.True(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0x2000, 1024 * 4096));
		Tables.Store32((0x2000u + 1023 * 4096u) >> 10, 0x401001u);
		Assert.False(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0x2000, 1024 * 4096));
	}

	[Theory]
	[InlineData(0u, 0u)]
	[InlineData(0xFFFFFFF0u, 17u)]
	public void RejectsEmptyOrOverflowingRanges(uint start, uint size)
	{
		SetUp();
		Assert.False(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, start, size));
	}

	[Fact]
	public void AllowsLastByteInAddressSpace()
	{
		SetUp();
		Map(0xFFFFF000);
		Assert.True(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0xFFFFFFFF, 1));
	}

	[Theory]
	[InlineData(0u, 0x2000u)]
	[InlineData(0x1001u, 0x2000u)]
	[InlineData(0x1000u, 0u)]
	[InlineData(0x1000u, 0x2001u)]
	[InlineData(0x1000u, 0xFFC01000u)]
	public void RejectsInvalidTableLocations(uint directory, uint tables)
	{
		SetUp();
		Assert.False(StartupMappingVerifier.IsWritableIdentityRange(new Pointer(directory), new Pointer(tables), 0x400000, 1));
	}

	[Theory]
	[InlineData(0x00003000u)]
	[InlineData(0x00003001u)]
	[InlineData(0x0000300Bu)]
	[InlineData(0x00003013u)]
	[InlineData(0x00003083u)]
	[InlineData(0x00004003u)]
	public void RejectsInvalidDirectoryEntry(uint value)
	{
		SetUp();
		Map(0x400000);
		Directory.Store32(4, value);
		Assert.False(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0x400000, 1));
	}

	[Theory]
	[InlineData(0x00400000u)]
	[InlineData(0x00400001u)]
	[InlineData(0x0040000Bu)]
	[InlineData(0x00400013u)]
	[InlineData(0x00400083u)]
	[InlineData(0x00401003u)]
	public void RejectsInvalidPageEntry(uint value)
	{
		SetUp();
		Map(0x400000);
		Tables.Store32(0x400000u >> 10, value);
		Assert.False(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0x400000, 1));
	}

	[Fact]
	public void PermitsUserAccessedAndDirtyFlags()
	{
		SetUp();
		Map(0x400000);
		Directory.Store32(4, 0x3027);
		Tables.Store32(0x400000u >> 10, 0x400067);
		Assert.True(StartupMappingVerifier.IsWritableIdentityRange(Directory, Tables, 0x400000, 1));
	}
}
