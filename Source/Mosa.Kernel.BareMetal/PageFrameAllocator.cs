// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class PageFrameAllocator
{
	#region Public Members

	public static uint TotalPages { get; private set; }

	public static uint UsedPages { get; private set; }

	public static uint FreePages { get; private set; }

	#endregion Public Members

	#region Private Members

	private static BitMapIndexTable BitMapIndexTable;

	private static Pointer PhysicalMemoryEnd;

	private static uint MinimumAvailablePage;
	private static uint MaximumAvailablePage;
	private static uint MinimumReservedPage;
	private static uint MaximumReservedPage;

	private static uint SearchNextStartPage;
	private static int allocatorLock;

	#endregion Private Members

	#region Public API

	public static void Setup()
	{
		Debug.WriteLineM1("D", "memory", "page_frame_allocator.setup.begin");

		var bitMapIndexPage = BootPageAllocator.AllocatePage();
		BitMapIndexTable = new BitMapIndexTable(bitMapIndexPage);

		PhysicalMemoryEnd = BootMemoryMap.GetPhysicalMemoryEnd();

		if (!BootMemoryMapMath.TryGetTotalPages(PhysicalMemoryEnd.ToUInt64(), Page.Size, out var totalPages))
			Debug.Fatal();
		TotalPages = totalPages;
		var pagesPerBitMap = Page.Size * 8;
		var bitMapCount = TotalPages / pagesPerBitMap;
		if (TotalPages % pagesPerBitMap != 0)
			bitMapCount++;

		if (bitMapCount > Page.Size / (uint)Pointer.Size)
			Debug.Fatal();

		for (var i = 0u; i < bitMapCount; i++)
		{
			var bitmap = BootPageAllocator.AllocatePage();
			Page.ClearPage(bitmap);

			BitMapIndexTable.AddBitMapEntry(i, bitmap);
		}

		MinimumAvailablePage = TotalPages;
		MaximumAvailablePage = 0;
		MinimumReservedPage = TotalPages;
		MaximumReservedPage = 0;

		var entries = BootMemoryMap.GetBootMemoryMapEntryCount();

		// pass 0 - mark available pages
		for (var i = 0u; i < entries; i++)
		{
			var entry = BootMemoryMap.GetBootMemoryMapEntry(i);

			if (!entry.IsAvailable)
				continue;

			if (!BootMemoryMapMath.TryGetAvailablePageRange(entry.StartAddress.ToUInt64(), entry.Size, Page.Size, TotalPages,
				out var startPage, out var pages))
				continue;

			var endPage = startPage + pages - 1;

			MinimumAvailablePage = Math.Min(MinimumAvailablePage, startPage);
			MaximumAvailablePage = Math.Max(MaximumAvailablePage, endPage);

			Debug.WriteLineM1("D", "memory", "page_range.available", "start", startPage, "end", endPage);

			SetPageBitMapEntry(startPage, pages, true);
		}

		// pass 1 - unmark reserved pages
		for (var i = 0u; i < entries; i++)
		{
			var entry = BootMemoryMap.GetBootMemoryMapEntry(i);

			if (entry.IsAvailable)
				continue;

			if (!BootMemoryMapMath.TryGetReservedPageRange(entry.StartAddress.ToUInt64(), entry.Size, Page.Size, TotalPages,
				out var startPage, out var pages))
				continue;

			var endPage = startPage + pages - 1;
			MinimumReservedPage = Math.Min(MinimumReservedPage, startPage);
			MaximumReservedPage = Math.Max(MaximumReservedPage, endPage);

			Debug.WriteLineM1("D", "memory", "page_range.reserved", "start", startPage, "end", endPage);

			SetPageBitMapEntry(startPage, pages, false);
		}

		SearchNextStartPage = MinimumAvailablePage;

		ReserveMemory();
		FreePages = CountFreePages();
		Debug.WriteLineM1("I", "memory", "page_frame_allocator.ready", "total_pages", TotalPages, "free_pages", FreePages);
	}

	public static void Release(Pointer page, uint count)
	{
		var state = Lock();
		try
		{
			ReleaseLocked(page, count);
		}
		finally
		{
			Unlock(state);
		}
	}

	private static void ReleaseLocked(Pointer page, uint count)
	{
		if (page.IsNull || count == 0 || count > UsedPages || page.ToUInt64() % Page.Size != 0)
			Debug.Fatal();

		var start = ConvertToPageNumber(page);
		if (start >= TotalPages || count > TotalPages - start)
			Debug.Fatal();

		if (Platform.IsPageFrameReleaseProtected(page, count))
		{
			Debug.WriteLine("PageFrameAllocator: refusing release of protected platform memory");
			Debug.WriteLineM1("E", "memory", "page_frame.release_protected", "address", page, "pages", count);
			Debug.Fatal();
		}

		for (var index = start; index < start + count; index++)
		{
			if (!IsPageAllocated(index))
				Debug.Fatal();
		}

		SetPageBitMapEntry(start, count, true);
		UsedPages -= count;
		FreePages += count;
	}

	public static Pointer Allocate()
	{
		return Allocate(1, 1);
	}

	public static Pointer Allocate(uint count, uint alignment = 1)
	{
		//Debug.WriteLine("PageFrameAllocator::Allocate()");
		//Debug.WriteLine(" > Reserve Pages: ", count);

		if (count == 0)
			return Pointer.Zero;

		if (alignment == 0)
			alignment = 1;

		var state = Lock();
		try
		{
			return AllocateLocked(count, alignment);
		}
		finally
		{
			Unlock(state);
		}
	}

	private static Pointer AllocateLocked(uint count, uint alignment)
	{
		var start = SearchNextStartPage;
		var at = start;
		var wrap = false;
		var alignmentMask = alignment - 1;
		var powerOfTwoAlignment = (alignment & alignmentMask) == 0;

		while (true)
		{
			uint restartAt;

			//Debug.WriteLine(" > @ ", at);

			if (at > MaximumAvailablePage || count - 1 > MaximumAvailablePage - at)
			{
				restartAt = MaximumAvailablePage + 1;
			}
			else if (powerOfTwoAlignment ? (at & alignmentMask) != 0 : at % alignment != 0)
			{
				// todo - skip to next aligned address rather then just increment
				restartAt = at + 1;
			}
			else if (CheckFreePage32(at, count, out restartAt))
			{
				// found space!
				if (UsedPages > TotalPages || count > TotalPages - UsedPages)
					Debug.Fatal();

				SetPageBitMapEntry(at, count, false);

				SearchNextStartPage = restartAt;
				UsedPages += count;
				FreePages -= count;

				//Debug.WriteLine(" > Return: ", new Hex(at));

				var address = (ulong)at * Page.Size;
				if (address > ulong.MaxValue - (ulong)(count - 1) * Page.Size || address + (ulong)count * Page.Size > PhysicalMemoryEnd.ToUInt64() ||
					Pointer.Size == 4 && address + (ulong)count * Page.Size > BootPhysicalRange.X86AddressSpaceSize)
					Debug.Fatal();
				return new Pointer(address);
			}
			else
			{
				at = restartAt;
			}

			if (restartAt > MaximumAvailablePage || restartAt > TotalPages)
			{
				// Wrap around to the start of the bitmap.
				restartAt = MinimumAvailablePage;

				if (wrap)
				{
					Debug.WriteLine("PageFrameAllocator: no suitable physical frames");
					Debug.WriteLineM1("E", "memory", "page_frame.allocation_failed", "pages", count, "alignment", alignment);
					Debug.Fatal();
				}

				wrap = true;
			}

			if (at < start && restartAt > start)
			{
				// looped around in the search
				// quit, as there are no free pages

				Debug.WriteLineM1("E", "memory", "page_frame.allocation_failed");
				Debug.Fatal();

				return Pointer.Zero;
			}

			at = restartAt;
		}
	}

	public static void ReservePage(uint page)
	{
		ReservePages(page, 1);
	}

	public static void ReservePages(uint pages, uint count)
	{
		var state = Lock();
		try
		{
			if (count == 0)
				return;
			if (pages >= TotalPages || count > TotalPages - pages)
				Debug.Fatal();

			var newlyReserved = 0u;
			for (var index = pages; index < pages + count; index++)
			{
				if (!IsPageAllocated(index))
					newlyReserved++;
			}

			if (newlyReserved > FreePages)
				Debug.Fatal();
			SetPageBitMapEntry(pages, count, false);
			FreePages -= newlyReserved;
		}
		finally
		{
			Unlock(state);
		}
	}

	private static uint Lock()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		while (Interlocked.CompareExchange(ref allocatorLock, 1, 0) != 0)
		{
			Platform.Interrupt.ServicePendingShootdown();
		}
		return state;
	}

	private static void Unlock(uint state)
	{
		Interlocked.Exchange(ref allocatorLock, 0);
		Platform.Interrupt.Restore(state);
	}

	public static uint ConvertToPageNumber(Pointer page)
	{
		var pageNumber = page.ToUInt64() / Page.Size;
		if (pageNumber >= TotalPages || pageNumber > uint.MaxValue)
			Debug.Fatal();
		return (uint)pageNumber;
	}

	#endregion Public API

	#region Private API

	private static void SetPageBitMapEntry(uint start, uint count, bool set)
	{
		if (count == 0)
			return;

		if (start >= TotalPages || count > TotalPages - start)
			Debug.Fatal();

		var at = start;

		// TODO: Acquire lock

		while (count > 0)
		{
			var index = at >> 15;            // upper 15+ bits
			var bitoffset = at & 0x7FFF;     // lower 15 bits
			var offset = bitoffset >> 3;     // byte offset

			var bitmap = BitMapIndexTable.GetBitMapEntry(index);

			if (at % 64 == 0 && count >= 64 && bitoffset <= (32768 - 64))
			{
				// 64 bit update
				bitmap.Store64(offset, set ? ulong.MaxValue : 0);

				at += 64;
				count -= 64;
			}
			else if (at % 32 == 0 && count >= 32 && bitoffset <= (32768 - 32))
			{
				// 32 bit update
				bitmap.Store32(offset, set ? uint.MaxValue : 0);

				at += 32;
				count -= 32;
			}
			else if (at % 8 == 0 && count >= 8 && bitoffset <= (32768 - 8))
			{
				// 8 bit update
				bitmap.Store8(offset, set ? byte.MaxValue : (byte)0);

				at += 8;
				count -= 8;
			}
			else
			{
				// one bit at a time
				var value = bitmap.Load8(offset);

				var shift = at & 0b111;
				var bit = (byte)(1 << ((int)shift));

				value = (byte)(set ? (value | bit) : (value & ~bit));

				bitmap.Store8(offset, value);

				at += 1;
				count -= 1;
			}
		}
	}

	private static bool IsPageAllocated(uint page)
	{
		var index = page >> 15;
		var bitoffset = page & 0x7FFF;
		var bitmap = BitMapIndexTable.GetBitMapEntry(index);
		var value = bitmap.Load8(bitoffset >> 3);
		return (value & (1 << (int)(page & 0b111))) == 0;
	}

	private static uint CountFreePages()
	{
		var count = 0u;

		for (var page = 0u; page < TotalPages; page++)
		{
			if (!IsPageAllocated(page))
				count++;
		}

		return count;
	}

	private static bool CheckFreePage32(uint at, uint count, out uint next)
	{
		next = at;

		//Debug.WriteLine("CheckFreePage32:PhysicalPageAllocator()");
		//Debug.WriteLine(" > count = ", count);

		while (count > 0)
		{
			var index = at >> 15;              // upper 15+ bits -> index to bitmap
			var bitoffset = at & 0x7FFF;       // lower 15 bits -> bit in bitmap
			var offset = (bitoffset >> 5) * 4; // offset to 32bit value

			var startbit = at & 0b11111;       // 0x1F = 5 bits on

			// This search also runs in the page-fault handler; avoid safepoint-capable helpers on its normal path.
			var availableBits = 32 - startbit;
			var bitlen = availableBits <= count ? availableBits : count;
			var mask = bitlen == 32 ? uint.MaxValue : (~(uint.MaxValue << (int)bitlen)) << (int)startbit; // NOTE: 32bit specific

			var bitmap = BitMapIndexTable.GetBitMapEntry(index); // NOTE: 32bit specific
			var value = bitmap.Load32(offset);

			var maskvalue = (~value) & mask;

			if (bitlen == 0)
				Debug.Assert(false, "PhysicalPageAllocator::CheckFreePage32() -> bitlen != 0");

			if (maskvalue == 0)
			{
				next = at + bitlen;
				count -= bitlen;
				at += bitlen;
			}
			else
			{
				// Future optimization: return nextAt page of the first available bit after the first unavailble bit, and if not, then start at next 32-bit aligned page number
				next = at + 1;

				return false;
			}
		}

		return true;
	}

	private static void ReserveMemory()
	{
		// Reserve the first page
		SetPageBitMapEntry(0, 1, false);

		// Reserve Boot Page Allocator
		var region = Platform.GetBootReservedRegion();
		var startPage = (uint)(region.Address.ToUInt64() / Page.Size);
		var pageCount = (uint)(region.Size / Page.Size);
		if (startPage >= TotalPages || pageCount > TotalPages - startPage)
			Debug.Fatal();
		SetPageBitMapEntry(startPage, pageCount, false);

		// Reserve first 24MB (wide enough to cover initial stack and kernel)
		SetPageBitMapEntry(0, 24 * 1024 * 1024 / Page.Size, false);

		// TODO - initial stack
		// TODO - reserve kernel code + memory
	}

	#endregion Private API
}
