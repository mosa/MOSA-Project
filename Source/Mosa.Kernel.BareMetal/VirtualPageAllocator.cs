// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class VirtualPageAllocator
{
	#region Private Members

	// FUTURE:
	// List of page pools (representing physical pages)
	// Page pool consist of bitmap + # of entries + # of free entries

	private static ulong NextAvailablePage;
	private static int allocatorLock;

	#endregion Private Members

	#region Public API

	public static void Setup()
	{
		// TODO
		// Allocates the virtual memory map
		// Identity Map first x MB of memory

		NextAvailablePage = 0x40000000 / Page.Size;    // 1GB
	}

	public static Pointer ReservePage()
	{
		return ReservePages(1);
	}

	public static Pointer ReservePages(uint count = 1)
	{
		if (count == 0)
			Debug.Fatal();

		var architecture = Platform.GetPlatformArchitecture();
		if (architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.ARM32)
			return PageFrameAllocator.Allocate(count);

		if (architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.ARM64 ||
			architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.RISCV64)
		{
			var physical = PageFrameAllocator.Allocate(count);
			if (physical.IsNull)
			{
				Debug.WriteLine("VirtualPageAllocator: unable to allocate direct-mapped physical pages");
				Debug.Fatal();
			}

			var mapped = Platform.GetVirtualAddressFromPhysical(physical);
			if (mapped.IsNull || (ulong)count * Page.Size > ulong.MaxValue - mapped.ToUInt64())
			{
				Debug.WriteLine("VirtualPageAllocator: invalid direct mapping");
				Debug.Fatal();
			}

			var page = mapped;
			for (var index = 0u; index < count; index++)
			{
				Page.ClearPage(page);
				page += Page.Size;
			}

			return mapped;
		}

		const ulong X86AddressLimit = 0xF0000000;
		const ulong X64AddressLimit = 0x0000800000000000;
		var addressLimit = Pointer.Size == 4 ? X86AddressLimit : X64AddressLimit;
		var maximumPage = addressLimit / Page.Size;

		var state = Lock();
		try
		{
			var availablePage = Platform.PageTable.FindAvailableVirtualPage(NextAvailablePage, count, maximumPage);
			if (availablePage < NextAvailablePage || availablePage >= maximumPage || count > maximumPage - availablePage)
			{
				Debug.WriteLineM1("E", "memory", "virtual_page.range_unavailable");
				Debug.Fatal();
			}

			var available = new Pointer(availablePage * Page.Size);
			NextAvailablePage = availablePage + count;
			return available;
		}
		finally
		{
			Unlock(state);
		}
	}

	public static void Release(Pointer virtualPage, uint count)
	{
		Debug.WriteLineM1("E", "memory", "virtual_page.release_unsupported");
		Debug.Fatal();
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

	public static Pointer Allocate(Pointer virtualPage)
	{
		var physicalPage = PageFrameAllocator.Allocate();
		if (physicalPage.IsNull)
		{
			Debug.WriteLineM1("E", "memory", "virtual_page.physical_allocation_failed");
			Debug.Fatal();
		}

		Map(virtualPage, physicalPage);

		Page.ClearPage(virtualPage);

		return physicalPage;
	}

	public static void AllocatePages(Pointer virtualStart, uint count)
	{
		var virtualPage = virtualStart;
		for (var page = 0u; page < count; page++)
		{
			Allocate(virtualPage);
			virtualPage += Page.Size;
		}
	}

	public static void Map(Pointer virtualPage, Pointer physicalPage)
	{
		PageTable.MapVirtualAddressToPhysical(virtualPage, physicalPage, true);
	}

	public static Pointer GetPhysicalAddress(Pointer virtualPage)
	{
		return PageTable.GetPhysicalAddressFromVirtual(virtualPage);
	}

	public static Pointer MapPhysical(Pointer physicalStart, uint size, bool virtualMap = false)
	{
		// Must be page aligned
		if (size == 0 || physicalStart.ToUInt64() % Page.Size != 0 || size % Page.Size != 0)
			return Pointer.Zero;

		var pages = size / Page.Size;
		var start64 = physicalStart.ToUInt64() / Page.Size;

		if (start64 < PageFrameAllocator.TotalPages)
		{
			var start = (uint)start64;
			var trackedPages = PageFrameAllocator.TotalPages - start;
			PageFrameAllocator.ReservePages(start, pages < trackedPages ? pages : trackedPages);
		}

		if (virtualMap)
		{
			var virtualStart = VirtualPageAllocator.ReservePages(pages);

			for (var offset = 0u; offset < size; offset += Page.Size)
			{
				PageTable.MapVirtualAddressToPhysical(virtualStart + offset, physicalStart + offset, true);
			}

			return virtualStart;
		}
		else
		{
			for (var offset = 0u; offset < size; offset += Page.Size)
			{
				PageTable.MapVirtualAddressToPhysical(physicalStart + offset, physicalStart + offset, true);
			}

			return physicalStart;
		}
	}

	#endregion Public API
}
