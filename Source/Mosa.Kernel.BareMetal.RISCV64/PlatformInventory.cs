// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>
/// Owns the validated boot inventory shared by memory, serial, timer, and PLIC
/// drivers. Legacy images without firmware arguments retain the QEMU virt map.
/// </summary>
internal static class PlatformInventory
{
	private const ulong MaximumDeviceTreeSize = 16 * 1024 * 1024;
	private const ulong PageSize = 0x1000;
	private const ulong RequiredGCHeapSize = 16 * 1024 * 1024;
	private const ulong MaximumTrackedPhysicalMemory = 64UL * 1024 * 1024 * 1024;
	private static RISCV64PlatformInventory inventory;
	private static bool discovered;
	private static ulong ramAddress;
	private static ulong ramSize;
	private static ulong imageEnd;
	private static ulong deviceTreeAddress;
	private static ulong deviceTreeSize;
	private static ulong initialStackAddress;
	private static ulong bootStackAddress;
	private static ulong bootReservedAddress;
	private static ulong initialGCAddress;
	private static ulong initialGCSize;
	private static ulong availableAddress;
	private static ulong availableSize;
	private static ulong framebufferAddress;
	private static ulong framebufferSize;
	private static ulong framebufferWorkspaceAddress;
	private static ulong framebufferWorkspaceSize;
	private static bool ramfbRequested;
	private static bool ramfbConfigured;

	internal static ulong RamAddress => ramAddress;
	internal static ulong RamSize => ramSize;
	internal static ulong RamEnd => ramAddress + ramSize;
	internal static ulong ImageEnd => imageEnd;
	internal static ulong DeviceTreeAddress => deviceTreeAddress;
	internal static ulong DeviceTreeSize => deviceTreeSize;
	internal static ulong InitialStackAddress => initialStackAddress;
	internal static ulong BootStackAddress => bootStackAddress;
	internal static ulong BootStackSize => InitialLayout.BootStackSize;
	internal static ulong BootReservedAddress => bootReservedAddress;
	internal static ulong BootReservedSize => InitialLayout.BootReservedSize;
	internal static ulong InitialGCAddress => initialGCAddress;
	internal static ulong InitialGCSize => initialGCSize;
	internal static ulong AvailableAddress => availableAddress;
	internal static ulong AvailableSize => availableSize;
	internal static uint ReservationCount => inventory.ReservationCount;
	internal static RISCV64MemoryReservation GetReservation(int index) => inventory.GetReservation(index);
	internal static ulong UartAddress => discovered ? inventory.UartAddress : 0x10000000;
	internal static uint UartInterrupt => discovered ? inventory.UartInterrupt : 10;
	internal static ulong PlicAddress => discovered ? inventory.PlicAddress : 0x0C000000;
	internal static ulong PlicSize => discovered ? inventory.PlicSize : 0x00600000;
	internal static uint MaximumInterrupt => discovered ? inventory.MaximumInterrupt : 95;
	internal static uint SupervisorContext => discovered ? inventory.SupervisorContext : 1;
	internal static ulong TimerFrequency => discovered ? inventory.TimerFrequency : 10000000;
	internal static ulong RtcAddress => discovered ? inventory.RtcAddress : 0;
	internal static ulong RtcSize => discovered ? inventory.RtcSize : 0;
	internal static bool VirtIOEnabled => discovered && BootOptions.IsValue("virtio", "mmio") && BootOptions.IsValue("virtio-dma", "coherent");
	internal static uint MmioDeviceCount => VirtIOEnabled ? inventory.MmioDeviceCount : 0;
	internal static RISCV64MmioDevice GetMmioDevice(int index) => inventory.GetMmioDevice(index);
	internal static ulong PoweroffAddress => discovered ? inventory.PoweroffAddress + inventory.PoweroffOffset : 0;
	internal static uint PoweroffValue => discovered ? inventory.PoweroffValue : 0;
	internal static bool Discovered => discovered;
	internal static ulong FramebufferAddress => framebufferAddress;
	internal static uint FramebufferSize => (uint)framebufferSize;
	internal static ulong FramebufferWorkspaceAddress => framebufferWorkspaceAddress;
	internal static ulong FramebufferWorkspaceSize => framebufferWorkspaceSize;
	internal static bool RamfbConfigured => ramfbConfigured;
	internal static bool RamfbRequested => ramfbRequested;

	internal static void Initialize(RISCV64BootInfo bootInfo)
	{
		discovered = false;
		inventory = default;
		framebufferAddress = 0;
		framebufferSize = 0;
		framebufferWorkspaceAddress = 0;
		framebufferWorkspaceSize = 0;
		ramfbConfigured = false;
		ramfbRequested = BootOptions.IsValue("ui", "gui") && BootOptions.IsValue("windowsdisplay", "ramfb");
		if (bootInfo.DeviceTreeAddress == 0)
		{
			var fallback = new RISCV64PlatformInventory
			{
				RamAddress = InitialLayout.RamAddress,
				RamSize = InitialLayout.RamSize,
			};
			if (!TryConfigureMemory(fallback, bootInfo, 0, 0))
			{
				Debug.WriteLine("M1 E platform inventory.invalid arch=riscv64");
				Debug.Fatal();
				return;
			}
			inventory = fallback;
			return;
		}
		if (!RISCV64DeviceTree.TryParse(new Pointer(bootInfo.DeviceTreeAddress), MaximumDeviceTreeSize, bootInfo.BootHartId, out var parsed))
		{
			Debug.WriteLine("M1 E platform devicetree.invalid arch=riscv64");
			Debug.Fatal();
			return;
		}

		if (parsed.RamAddress > ulong.MaxValue - parsed.RamSize || parsed.PlicAddress > ulong.MaxValue - parsed.PlicSize ||
			parsed.SupervisorContext == 0 || parsed.ProcessorCount != 1 || !TryConfigureMemory(parsed, bootInfo, bootInfo.DeviceTreeAddress, parsed.DeviceTreeSize))
		{
			Debug.WriteLine("M1 E platform inventory.invalid arch=riscv64");
			Debug.Fatal();
			return;
		}
		inventory = parsed;
		discovered = true;
		if (ramfbRequested)
		{
			var workspaceSize = RamfbProtocol.AlignToPage(16 + RamfbProtocol.ConfigurationSize);
			var size = RamfbProtocol.AlignToPage(RamfbProtocol.FramebufferSize);
			if (workspaceSize == 0 || size == 0 || size > availableSize || workspaceSize > availableSize - size)
				return;
			var remaining = availableSize - size - workspaceSize;
			if (remaining < RequiredGCHeapSize + PageSize)
				return;
			var candidateFramebuffer = availableAddress + remaining + workspaceSize;
			var candidateWorkspace = availableAddress + remaining;
			if (!Ramfb.TryConfigure(parsed, candidateWorkspace, candidateFramebuffer))
				return;
			ramfbConfigured = true;
			framebufferWorkspaceAddress = candidateWorkspace;
			framebufferWorkspaceSize = workspaceSize;
			framebufferAddress = candidateFramebuffer;
			framebufferSize = size;
			availableSize = remaining;
		}
	}

	private static bool TryConfigureMemory(RISCV64PlatformInventory parsed, RISCV64BootInfo bootInfo, ulong treeAddress, ulong treeSize)
	{
		if (parsed.RamAddress > ulong.MaxValue - parsed.RamSize)
			return false;
		var parsedRamEnd = parsed.RamAddress + parsed.RamSize;
		var stackAddress = bootInfo.InitialStackAddress;
		if (parsedRamEnd > MaximumTrackedPhysicalMemory || stackAddress < InitialLayout.BootStackSize || stackAddress > parsedRamEnd ||
			bootInfo.ImageStart < parsed.RamAddress || bootInfo.ImageStart >= bootInfo.ImageEnd || bootInfo.ImageEnd > parsedRamEnd ||
			(bootInfo.ImageEnd & (PageSize - 1)) != 0 || (stackAddress & (PageSize - 1)) != 0)
			return false;
		var stackBottom = stackAddress - InitialLayout.BootStackSize;
		if (stackBottom < parsed.RamAddress || stackBottom - parsed.RamAddress < InitialLayout.BootReservedSize)
			return false;
		var bootArena = stackBottom - InitialLayout.BootReservedSize;
		if ((bootArena & (PageSize - 1)) != 0)
			return false;

		var treeStart = 0UL;
		var treeReservedEnd = 0UL;
		if (treeSize != 0)
		{
			if (treeAddress > ulong.MaxValue - treeSize || treeAddress > ulong.MaxValue - (PageSize - 1))
				return false;
			var treeEnd = treeAddress + treeSize;
			treeStart = treeAddress & ~(PageSize - 1);
			treeReservedEnd = (treeEnd + PageSize - 1) & ~(PageSize - 1);
			if (treeReservedEnd < treeEnd || treeStart < parsed.RamAddress || treeReservedEnd > parsedRamEnd ||
				Overlaps(treeStart, treeReservedEnd, bootInfo.ImageStart, bootInfo.ImageEnd) ||
				Overlaps(treeStart, treeReservedEnd, bootArena, stackAddress))
				return false;
		}

		var firstReserved = treeSize != 0 && treeStart < bootArena ? treeStart : bootArena;
		for (var index = 0; index < (int)parsed.ReservationCount; index++)
		{
			var reservation = parsed.GetReservation(index);
			if (reservation.Size > parsedRamEnd - parsed.RamAddress || reservation.Address < parsed.RamAddress ||
				reservation.Address > parsedRamEnd - reservation.Size || (reservation.Address & (PageSize - 1)) != 0 ||
				(reservation.Size & (PageSize - 1)) != 0 ||
				Overlaps(reservation.Address, reservation.Address + reservation.Size, bootInfo.ImageStart, bootInfo.ImageEnd) ||
				Overlaps(reservation.Address, reservation.Address + reservation.Size, bootArena, stackAddress))
				return false;
			if (reservation.Address >= bootInfo.ImageEnd && reservation.Address < firstReserved)
				firstReserved = reservation.Address;
		}
		if (bootInfo.ImageEnd > firstReserved || firstReserved - bootInfo.ImageEnd < InitialLayout.InitialGCSize + RequiredGCHeapSize + PageSize ||
			!TryValidateBootArenaCapacity(parsedRamEnd))
			return false;
		if (!TryFindInitialGCRange(parsed, bootInfo.ImageEnd, firstReserved, out var initialGCAddress))
			return false;
		var initialGCEnd = initialGCAddress + InitialLayout.InitialGCSize;
		if (treeSize != 0 && Overlaps(initialGCAddress, initialGCEnd, treeStart, treeReservedEnd))
			return false;

		ramAddress = parsed.RamAddress;
		ramSize = parsed.RamSize;
		imageEnd = bootInfo.ImageEnd;
		deviceTreeAddress = treeStart;
		deviceTreeSize = treeReservedEnd - treeStart;
		initialStackAddress = stackAddress;
		bootStackAddress = stackBottom;
		bootReservedAddress = bootArena;
		PlatformInventory.initialGCAddress = initialGCAddress;
		initialGCSize = InitialLayout.InitialGCSize;
		availableAddress = initialGCEnd;
		availableSize = firstReserved - availableAddress;
		return availableSize >= RequiredGCHeapSize + PageSize;
	}

	private static bool TryValidateBootArenaCapacity(ulong physicalEnd)
	{
		const ulong pagesPerBitmapPage = PageSize * 8;
		const ulong fixedBootPages = 4; // memory map, bitmap index, GC heap list, virtual heap list
		var totalPages = physicalEnd / PageSize;
		if (totalPages == 0 || physicalEnd % PageSize != 0)
			return false;
		var bitmapPages = totalPages / pagesPerBitmapPage;
		if (totalPages % pagesPerBitmapPage != 0)
			bitmapPages++;
		var requiredPages = fixedBootPages + bitmapPages;
		return requiredPages >= fixedBootPages && requiredPages <= InitialLayout.BootReservedSize / PageSize;
	}

	private static bool TryFindInitialGCRange(RISCV64PlatformInventory parsed, ulong imageEnd, ulong firstReserved, out ulong address)
	{
		address = imageEnd;
		for (var pass = 0; pass <= (int)parsed.ReservationCount; pass++)
		{
			if (address > firstReserved || InitialLayout.InitialGCSize > firstReserved - address)
				return false;
			var requiredEnd = address + InitialLayout.InitialGCSize;
			var moved = false;
			for (var index = 0; index < (int)parsed.ReservationCount; index++)
			{
				var reservation = parsed.GetReservation(index);
				var reservationEnd = reservation.Address + reservation.Size;
				if (requiredEnd <= reservation.Address || reservationEnd <= address)
					continue;
				if (reservationEnd > firstReserved)
					return false;
				address = reservationEnd;
				moved = true;
				break;
			}
			if (!moved)
				return true;
		}
		return false;
	}

	internal static bool IsMmioDeviceRange(ulong address, ulong size)
	{
		if (!VirtIOEnabled || size == 0 || address > ulong.MaxValue - size)
			return false;
		var end = address + size;
		for (var index = 0; index < (int)inventory.MmioDeviceCount; index++)
		{
			var device = inventory.GetMmioDevice(index);
			if (address >= device.Address && end <= device.Address + device.Size)
				return true;
		}
		return false;
	}

	private static bool Overlaps(ulong firstStart, ulong firstEnd, ulong secondStart, ulong secondEnd) =>
		firstStart < secondEnd && secondStart < firstEnd;
}
