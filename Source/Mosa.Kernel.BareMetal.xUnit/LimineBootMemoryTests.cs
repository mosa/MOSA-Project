// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.ARM64;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class LimineBootMemoryTests
{
	private const ulong Request = 0x100;
	private const ulong Map = 0x200;
	private const ulong DirectMap = 0x240;
	private const ulong Entries = 0x300;
	private const ulong First = 0x400;
	private const ulong Second = 0x420;
	private const ulong Offset = 0x10000000;
	private const ulong Size = 0x2000;

	private static void SetUp()
	{
		Pointer.Memory = new byte[4096];
		new Pointer(Request).Store64(88, Map);
		new Pointer(Request).Store64(136, DirectMap);
		new Pointer(Map).Store64(8, 2);
		new Pointer(Map).Store64(16, Entries);
		new Pointer(DirectMap).Store64(8, Offset);
		new Pointer(Entries).Store64(0, First);
		new Pointer(Entries).Store64(8, Second);
		SetEntry(First, 0x1001, 0x4FFF, 0);
		SetEntry(Second, 0x8000, 0x4000, 1);
	}

	private static void SetEntry(ulong address, ulong start, ulong length, ulong type)
	{
		var entry = new Pointer(address);

		entry.Store64(0, start);
		entry.Store64(8, length);
		entry.Store64(16, type);
	}

	private static void AssertRejected()
	{
		Assert.False(LimineBootMemory.TrySelect(Request, Size, out var address, out var offset));
		Assert.Equal(0UL, address);
		Assert.Equal(0UL, offset);
	}

	[Fact]
	public void SelectsAlignedUsableRangeAndReturnsDirectMap()
	{
		SetUp();

		Assert.True(LimineBootMemory.TrySelect(Request, Size, out var address, out var offset));
		Assert.Equal(0x2000UL, address);
		Assert.Equal(Offset, offset);
	}

	[Fact]
	public void BootStateRequiresValidReservationsAndInitializesOnce()
	{
		SetUp();

		Assert.False(LimineBootState.TryTranslate(0x2000, out _));
		Assert.False(LimineBootState.TryInitialize(Request, 0, 0x1000));
		Assert.False(LimineBootState.TryInitialize(Request, 0x1000, 0));
		Assert.False(LimineBootState.TryInitialize(Request, 0x1001, 0x1000));
		Assert.False(LimineBootState.TryInitialize(Request, 0x1000, 0x100000000));
		Assert.True(LimineBootState.TryInitialize(Request, 0x1000, 0x1000));
		Assert.Equal(0x2000UL, LimineBootState.BootAddress);
		Assert.Equal(0x1000UL, LimineBootState.BootSize);
		Assert.Equal(0x3000UL, LimineBootState.HeapAddress);
		Assert.Equal(0x1000UL, LimineBootState.HeapSize);
		Assert.True(LimineBootState.TryTranslate(0x3000, out var mapped));
		Assert.Equal(Offset + 0x3000, mapped);
		Assert.False(LimineBootState.TryTranslate(ulong.MaxValue, out _));
		Assert.False(LimineBootState.TryInitialize(Request, 0x1000, 0x1000));
		Assert.Equal(0x2000UL, LimineBootState.BootAddress);
	}

	[Fact]
	public void UsesLaterAvailableEntryWhenFirstIsTooSmall()
	{
		SetUp();
		SetEntry(First, 0x1000, 0x1000, 0);
		SetEntry(Second, 0x8000, 0x4000, 0);

		Assert.True(LimineBootMemory.TrySelect(Request, Size, out var address, out var offset));
		Assert.Equal(0x8000UL, address);
		Assert.Equal(Offset, offset);
	}

	[Fact]
	public void RejectsReservedOverlapEvenWhenListedLater()
	{
		SetUp();
		SetEntry(Second, 0x3000, 0x1000, 1);

		AssertRejected();
	}

	[Fact]
	public void AcceptsAdjacentReservedEntry()
	{
		SetUp();
		SetEntry(Second, 0x4000, 0x1000, 1);

		Assert.True(LimineBootMemory.TrySelect(Request, Size, out var address, out _));
		Assert.Equal(0x2000UL, address);
	}

	[Theory]
	[InlineData(0x8000UL, 0UL)]
	[InlineData(0xFFFFFFFFFFFFF000UL, 0x1000UL)]
	public void RejectsMalformedOtherEntry(ulong start, ulong length)
	{
		SetUp();
		SetEntry(Second, start, length, 1);

		AssertRejected();
	}

	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(0xFFFFFFFFFFFFFFF8UL)]
	public void RejectsInvalidEntryPointer(ulong entry)
	{
		SetUp();
		new Pointer(Entries).Store64(8, entry);

		AssertRejected();
	}

	[Theory]
	[InlineData(0UL)]
	[InlineData(4097UL)]
	public void RejectsInvalidEntryCount(ulong count)
	{
		SetUp();
		new Pointer(Map).Store64(8, count);

		AssertRejected();
	}

	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(0xFFFFFFFFFFFFFFF8UL)]
	public void RejectsInvalidEntryArray(ulong entries)
	{
		SetUp();
		new Pointer(Map).Store64(16, entries);

		AssertRejected();
	}

	[Fact]
	public void RejectsMissingOrMisalignedDirectMap()
	{
		SetUp();
		new Pointer(DirectMap).Store64(8, Offset + 1);
		AssertRejected();

		new Pointer(Request).Store64(136, 0);
		AssertRejected();
	}

	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(0xFFFFFFFFFFFFFFF8UL)]
	public void RejectsInvalidMemoryMapResponse(ulong map)
	{
		SetUp();
		new Pointer(Request).Store64(88, map);

		AssertRejected();
	}

	[Fact]
	public void RejectsMapWithoutUsableMemory()
	{
		SetUp();
		SetEntry(First, 0x1000, 0x5000, 1);

		AssertRejected();
	}

	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(0xFFFFFFFFFFFFFFF8UL)]
	public void RejectsInvalidRequest(ulong request)
	{
		SetUp();

		Assert.False(LimineBootMemory.TrySelect(request, Size, out var address, out var offset));
		Assert.Equal(0UL, address);
		Assert.Equal(0UL, offset);
	}
}
