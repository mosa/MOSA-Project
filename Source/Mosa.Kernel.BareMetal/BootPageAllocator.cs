// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public static class BootPageAllocator
{
	#region Private Members

	private static Pointer BootReserveStartPage;
	private static uint BootReserveSize;
	private static uint UsedPages;

	#endregion Private Members

	#region Public API

	/// <summary>Initializes the boot page allocator once during kernel startup or an isolated boot probe.</summary>
	public static void Setup()
	{
		Debug.WriteLineM1("D", "memory", "boot_page_arena.setup.begin");

		var region = Platform.GetBootReservedRegion();
		var architecture = Platform.GetPlatformArchitecture();
		var start = region.Address.ToUInt64();
		var pageSize = Page.Size;
		var pageSizeMask = (ulong)pageSize - 1;
		var size = region.Size;

		if (architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.ARM32)
		{
			var size32 = (uint)size;
			if ((start & pageSizeMask) != 0 || size == 0 || size > uint.MaxValue || (size32 & (pageSize - 1)) != 0)
				Debug.Fatal();

			BootReserveSize = size32 >> (int)Page.Shift;
		}
		else
		{
			var pageCount = size >> (int)Page.Shift;
			if ((start & pageSizeMask) != 0 || size == 0 || (size & pageSizeMask) != 0 || pageCount > uint.MaxValue)
				Debug.Fatal();

			BootReserveSize = (uint)pageCount;
		}

		var isX86Family = architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.X86 || architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.X64;
		if (Multiboot.Protocol == BootProtocol.MultibootV1 &&
			(!Multiboot.V1.TryGetMemoryMap(out _, out _) || Multiboot.V1.MemoryMapEntries == 0))
		{
			Debug.WriteLine("Multiboot v1 requires a valid E820 memory map; basic mem_* fields cannot prove boot-arena availability");
			Debug.Fatal();
		}
		if (isX86Family && !Platform.IsBootMemoryRangeAvailable(region.Address, region.Size))
		{
			Debug.WriteLine("Boot page arena is unavailable or overlaps boot-owned memory: ", new Hex(region.Address));
			Debug.Fatal();
		}

		BootReserveStartPage = region.Address;

		UsedPages = 0;

		Debug.WriteLineM1("I", "memory", "boot_page_arena.ready", "address", region.Address.ToUInt64(), "pages", BootReserveSize);
	}

	public static Pointer AllocatePage()
	{
		return AllocatePages(1);
	}

	public static Pointer AllocatePages(uint pages = 1)
	{
		if (pages == 0)
			return Pointer.Zero;

		if (UsedPages > BootReserveSize || pages > BootReserveSize - UsedPages)
			Debug.Fatal();

		var physicalAddress = BootReserveStartPage + UsedPages * Page.Size;
		var result = Platform.GetVirtualAddressFromPhysical(physicalAddress);
		UsedPages += pages;

		for (var index = 0u; index < pages; index++)
			Page.ClearPage(result + index * Page.Size);

		//Debug.WriteLine(" > Boot Pages Allocated @ ", new Hex(result));
		//Debug.WriteLine(" > Page count: ", pages);

		return result;
	}

	#endregion Public API
}
