// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[Mosa.Runtime.NoSafePoint]
internal static class PageTable
{
	private const ulong Present = 1;
	private const ulong ReadWrite = 2;
	private const ulong LargePage = 1UL << 7;
	private const ulong Protected = 1UL << 9;
	private const ulong PhysicalAddressMask = 0x000FFFFFFFFFF000UL;
	private const int MappingLockPollLimit = 10000000;
	private static ulong rootPhysicalAddress;
	private static int mappingLock;
	private static long protectedApicPhysical;
	private static ulong[] protectedIoApicPages;
	private static Pointer bootstrapIoApicLocalApicMapping;

	internal static Pointer BootstrapIoApicLocalApicMapping => bootstrapIoApicLocalApicMapping;

	public static void Setup()
	{
		rootPhysicalAddress = Native.GetCR3() & PhysicalAddressMask;
		if (rootPhysicalAddress == 0 || LimineBoot.GetVirtualAddressFromPhysical(new Pointer(rootPhysicalAddress)).IsNull)
		{
			Debug.WriteLineM1("E", "memory", "x64_page_table.root_unavailable");
			Debug.Fatal();
		}
	}

	public static void Initialize()
	{
		// Retain Limine's higher-half kernel and direct-map mappings.
	}

	public static void Enable()
	{
		AcpiProcessorDiscovery.Discover();
		PrepareIoApicMappings();
		PrepareBootstrapIoApicLocalApicMapping();
	}

	private static void PrepareBootstrapIoApicLocalApicMapping()
	{
		bootstrapIoApicLocalApicMapping = Pointer.Zero;
		if (protectedIoApicPages == null)
			return;

		if (!LocalAPIC.TryInspectBootstrap(out var physical, out var pat) ||
			!LocalAPIC.TryInspectMtrr(out var memoryType) ||
			!LimineBoot.IsDeviceMemoryRangeAllowed(physical, Page.Size) ||
			!TryBeginApicMapping(physical, pat, memoryType, true, false, out var mapping, out var state, out _, out _))
		{
			Debug.WriteLineM1("W", "interrupt", "x64_ioapic.bootstrap_apic_unavailable");
			return;
		}

		var valid = false;
		try
		{
			var id = mapping.Load32(0x20) >> 24;
			var version = mapping.Load32(0x30) & 0xFF;
			var expectedId = (uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF;
			valid = id == expectedId && version != 0 && version != 0xFF && IsWritableRange(mapping, Page.Size);
		}
		finally
		{
			valid &= FinishSecondaryApicProbe(physical, pat, memoryType, mapping, state);
		}

		if (!valid)
		{
			Debug.WriteLineM1("W", "interrupt", "x64_ioapic.bootstrap_apic_invalid");
			return;
		}

		bootstrapIoApicLocalApicMapping = mapping;
		Debug.WriteLineM1("I", "interrupt", "x64_ioapic.bootstrap_apic_prepared");
	}

	private static void PrepareIoApicMappings()
	{
		var inventory = AcpiProcessorDiscovery.Inventory;
		if (inventory == null || inventory.IoApics.Length == 0)
			return;

		var pages = new ulong[inventory.IoApics.Length];
		var state = LockMappings();
		try
		{
			if (!LocalAPIC.TryInspectBootstrap(out _, out var pat))
			{
				Debug.WriteLineM1("E", "memory", "x64_ioapic.apic_unavailable");
				return;
			}

			for (var index = 0; index < pages.Length; index++)
			{
				var physical = (ulong)inventory.IoApics[index].Address;
				if (!LimineBoot.IsDeviceMemoryRangeAllowed(physical, Page.Size) ||
					!IsIoApicMappingValid(physical, pat, out _))
				{
					Debug.WriteLineM1("E", "memory", "x64_ioapic.mapping_unavailable", "index", (ulong)index);
					return;
				}

				pages[index] = physical;
			}

			protectedIoApicPages = pages;
			Debug.WriteLineM1("I", "memory", "x64_ioapic.mappings_prepared", "count", (ulong)pages.Length);
		}
		finally
		{
			UnlockMappings(state);
		}
	}

	private static bool IsIoApicMappingValid(ulong physical, ulong pat, out Pointer mapping)
	{
		mapping = Pointer.Zero;
		if (!LocalAPIC.TryInspectMtrr(physical, out var type) ||
			!TryAuditCacheAliases(physical, pat, out var aliases, out var conflicts) ||
			!MtrrVerifier.AreAliasesDefinitelyUncached(type, pat, aliases, conflicts))
			return false;

		var candidate = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(physical));
		if (candidate.IsNull || !IsWritableRange(candidate, Page.Size) ||
			!TryGetPhysicalAddressFromVirtual(candidate, out var actual) || actual.ToUInt64() != physical)
			return false;

		mapping = candidate;
		return true;
	}

	internal static bool TryGetVerifiedIoApicMapping(int index, out Pointer mapping)
	{
		mapping = Pointer.Zero;
		var pages = protectedIoApicPages;
		if (pages == null || index < 0 || index >= pages.Length)
			return false;

		var state = LockMappings();
		try
		{
			return LocalAPIC.TryInspectBootstrap(out _, out var pat) &&
				IsIoApicMappingValid(pages[index], pat, out mapping);
		}
		finally
		{
			UnlockMappings(state);
		}
	}

	public static ulong FindAvailableVirtualPage(ulong startPage, uint count, ulong maximumPage)
	{
		var state = LockMappings();
		try
		{
			if (rootPhysicalAddress == 0 || (Native.GetCR3() & PhysicalAddressMask) != rootPhysicalAddress ||
				count == 0 || maximumPage > 0x800000000UL)
			{
				Debug.WriteLineM1("E", "memory", "x64_page_table.reservation_scan_invalid");
				Debug.Fatal();
			}

			var candidate = startPage;
			while (candidate <= maximumPage && count <= maximumPage - candidate)
			{
				var found = true;
				for (var offset = 0u; offset < count; offset++)
				{
					var page = candidate + offset;
					if (!IsMappedPage(page, out var level))
						continue;
					candidate = PageMappingVerifier.NextPageAfterLeaf(page, level);
					found = false;
					break;
				}
				if (found)
					return candidate;
			}
			return maximumPage;
		}
		finally
		{
			UnlockMappings(state);
		}
	}

	private static bool IsMappedPage(ulong page, out int leafLevel)
	{
		var address = page * Page.Size;
		var levels = (Native.GetCR4() & (1UL << 12)) != 0 ? 5 : 4;
		var tablePhysical = rootPhysicalAddress;
		leafLevel = 0;
		for (var level = levels; level > 0; level--)
		{
			if (!LimineBoot.TryGetFirmwareRange(tablePhysical, Page.Size, out var table))
			{
				Debug.WriteLineM1("E", "memory", "x64_page_table.reservation_table_inaccessible");
				Debug.Fatal();
			}
			var entry = table.Load64((int)(((address >> (12 + 9 * (level - 1))) & 0x1FF) * 8));
			if ((entry & Present) == 0)
			{
				if (level == 1 && (entry & Protected) != 0)
				{
					leafLevel = level;
					return true;
				}
				return false;
			}
			var large = level > 1 && (entry & LargePage) != 0;
			if (large && (level > 3 || !PageMappingVerifier.TryClassifyPhysicalLeaf(entry, level, 0, 0, out _, out _)))
			{
				Debug.WriteLineM1("E", "memory", "x64_page_table.reservation_large_page_invalid");
				Debug.Fatal();
			}
			if (level == 1 || large)
			{
				leafLevel = level;
				return true;
			}
			tablePhysical = entry & PhysicalAddressMask;
		}
		Debug.WriteLineM1("E", "memory", "x64_page_table.reservation_leaf_missing");
		Debug.Fatal();
		return true;
	}

	public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true)
	{
		var state = LockMappings();
		try
		{
			MapLocked(virtualAddress, physicalAddress, present);
		}
		finally
		{
			UnlockMappings(state);
		}
	}

	public static bool SetPageAccessible(Pointer virtualAddress, bool accessible)
	{
		var address = virtualAddress.ToUInt64();
		if ((address & (Page.Size - 1)) != 0 || rootPhysicalAddress == 0 ||
			(Native.GetCR3() & PhysicalAddressMask) != rootPhysicalAddress ||
			!PageMappingVerifier.IsCanonical(address, (Native.GetCR4() & (1UL << 12)) != 0))
			return false;

		var state = LockMappings();
		try
		{
			var tablePhysical = rootPhysicalAddress;
			var levels = (Native.GetCR4() & (1UL << 12)) != 0 ? 5 : 4;
			for (var level = levels; level > 0; level--)
			{
				if (!LimineBoot.TryGetFirmwareRange(tablePhysical, Page.Size, out var table))
					return false;
				var pointer = table + (((address >> (12 + 9 * (level - 1))) & 0x1FF) * 8);
				var entry = pointer.Load64();
				if (level > 1)
				{
					if ((entry & Present) == 0 || (entry & LargePage) != 0)
						return false;
					tablePhysical = entry & PhysicalAddressMask;
					continue;
				}

				var physical = entry & PhysicalAddressMask;
				if (physical == 0 || (entry & (1UL << 8)) != 0 ||
					!CanChangeBootloaderMapping(virtualAddress, new Pointer(physical), true))
					return false;
				if (accessible ? (entry & (Present | Protected)) != Protected : (entry & (Present | Protected)) != Present)
					return false;

				pointer.Store64(accessible ? (entry | Present) & ~Protected : (entry & ~Present) | Protected);
				TlbShootdown.Invalidate(address, TlbShootdownOperation.Protect);
				return true;
			}
			return false;
		}
		finally
		{
			UnlockMappings(state);
		}
	}

	internal static uint LockMappings()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		var slot = ApStartup.GetProcessorIndex();
		var apicId = (uint)((Native.CpuIdRBX(1, 0) >> 24) & 0xFF);
		// Store owner and lock together; a zero slot field means the slot is unknown.
		var owner = ((int)apicId + 1) << 9 | (slot >= 0 && slot < 256 ? slot + 1 : 0);
		for (var attempt = 0; ; attempt++)
		{
			var holder = Interlocked.CompareExchange(ref mappingLock, owner, 0);
			if (holder == 0)
				break;
			TlbShootdown.ServicePending();
			if (attempt == MappingLockPollLimit)
			{
				ReportMappingLockTimeout(holder);
				Debug.Fatal();
			}
			Native.Pause();
		}
		return state;
	}

	internal static int MappingLockOwner => Interlocked.CompareExchange(ref mappingLock, 0, 0);

	internal static int MappingLockOwnerSlot(int owner) => (owner & 0x1FF) - 1;

	internal static int MappingLockOwnerApicId(int owner) => (owner >> 9) - 1;

	internal static void ReportMappingLockTimeout(int owner)
	{
		Debug.WriteLineM1("E", "memory", "x64_page_table.lock_timeout", "holder_slot", (ulong)(uint)MappingLockOwnerSlot(owner),
			"holder_apic_id", (ulong)(uint)MappingLockOwnerApicId(owner));
	}

	internal static void UnlockMappings(uint state)
	{
		Interlocked.Exchange(ref mappingLock, 0);
		Platform.Interrupt.Restore(state);
	}

	internal static bool TryBeginSecondaryApicProbe(ulong physical, ulong pat, byte memoryType, out Pointer mapping, out uint state, out ulong root, out ulong pagingMode)
		=> TryBeginApicMapping(physical, pat, memoryType, BootOptions.IsValue("x64-ap-apic-register-test", "1"), true, out mapping, out state, out root, out pagingMode);

	internal static bool TryBeginSmpApic(ulong physical, ulong pat, byte memoryType, out Pointer mapping, out uint state, out ulong root, out ulong pagingMode)
		=> TryBeginApicMapping(physical, pat, memoryType, BootSettings.EnableSecondaryProcessors && LimineSecondaryProcessors.IsRequested, true, out mapping, out state, out root, out pagingMode);

	private static bool TryBeginApicMapping(ulong physical, ulong pat, byte memoryType, bool requested, bool requireSecondaryProcessors, out Pointer mapping, out uint state, out ulong root, out ulong pagingMode)
	{
		mapping = Pointer.Zero;
		root = 0;
		pagingMode = 0;
		state = LockMappings();
		if (!requested || (requireSecondaryProcessors && !LimineSecondaryProcessors.IsAvailable) ||
			!SecondaryApicProbeMappingValid(physical, pat, memoryType, out mapping))
		{
			UnlockMappings(state);
			return false;
		}
		var retained = Interlocked.CompareExchange(ref protectedApicPhysical, (long)physical, 0);
		if (retained != 0 && (ulong)retained != physical)
		{
			Debug.WriteLineM1("E", "memory", "x64_apic.protected_mapping_changed");
			UnlockMappings(state);
			return false;
		}
		var identity = new Pointer(physical);
		if (CanChangeBootloaderMapping(mapping, Pointer.Zero, false) ||
			CanChangeBootloaderMapping(Pointer.Zero, identity, true) ||
			(TryGetPhysicalAddressFromVirtual(identity, out var identityPhysical) && identityPhysical == identity &&
			 CanChangeBootloaderMapping(identity, Pointer.Zero, false)) ||
			!IsApicRangeProtected(physical, Page.Size) ||
			!IsApicRangeProtected(physical - Page.Size, 2 * Page.Size) ||
			IsApicRangeProtected(physical - Page.Size, Page.Size) ||
			!PlatformPlug.IsPageFrameReleaseProtected(identity, 1))
		{
			Debug.WriteLineM1("E", "memory", "x64_apic.mapping_protection_failed");
			UnlockMappings(state);
			return false;
		}
		if (retained == 0)
		{
			Debug.WriteLine("x64.LocalAPIC: audited mapping protected from remaps and release");
			Debug.WriteLineM1("I", "memory", "x64_apic.mapping_protected");
		}
		root = rootPhysicalAddress;
		pagingMode = Native.GetCR4() & (1UL << 12);
		return true;
	}

	internal static bool FinishSecondaryApicProbe(ulong physical, ulong pat, byte memoryType, Pointer mapping, uint state)
	{
		var valid = SecondaryApicProbeMappingValid(physical, pat, memoryType, out var current) && current == mapping;
		UnlockMappings(state);
		return valid;
	}

	internal static void RemapSecondaryTlbProbe(Pointer address, Pointer physical)
	{
		if (!BootOptions.IsValue("x64-ap-tlb-test", "1") || Interlocked.CompareExchange(ref mappingLock, 0, 0) == 0 ||
			address.IsNull || physical.IsNull || (address.ToUInt64() & 0xFFF) != 0 || (physical.ToUInt64() & 0xFFF) != 0)
		{
			Debug.WriteLineM1("E", "memory", "x64_page_table.tlb_probe_remap_invalid");
			Debug.Fatal();
		}
		MapLocked(address, physical, true);
	}

	private static bool SecondaryApicProbeMappingValid(ulong physical, ulong pat, byte memoryType, out Pointer mapping)
	{
		mapping = Pointer.Zero;
		if (!LocalAPIC.TryInspectBootstrap(out var actualPhysical, out var actualPat) ||
			actualPhysical != physical || actualPat != pat || !LocalAPIC.TryInspectMtrr(out var actualType) ||
			actualType != memoryType || !TryAuditCacheAliases(physical, pat, out var aliases, out var conflicts) ||
			!MtrrVerifier.AreAliasesDefinitelyUncached(memoryType, pat, aliases, conflicts))
			return false;
		var candidate = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(physical));
		if (candidate.IsNull || !TryGetPhysicalAddressFromVirtual(candidate, out var actual) || actual.ToUInt64() != physical)
			return false;
		mapping = candidate;
		return true;
	}

	internal static bool IsSmpApicMappingValid(ulong physical, ulong pat, byte memoryType, Pointer mapping)
		=> IsApicRangeProtected(physical, Page.Size) &&
			SecondaryApicProbeMappingValid(physical, pat, memoryType, out var current) && current == mapping;

	internal static bool TryReadBootstrapApicRegisters(out uint id, out uint version, out uint spurious)
	{
		id = 0;
		version = 0;
		spurious = 0;
		var state = LockMappings();
		try
		{
			if (!BootOptions.IsValue("x64-apic-register-test", "1") || LimineSecondaryProcessors.IsRequested ||
				!ProcessorInformation.IsAvailable || ProcessorInformation.FirmwareEnabled != 1)
			{
				Debug.WriteLine("x64.LocalAPIC: register probe requires one processor and no SMP request");
				Debug.WriteLineM1("E", "memory", "x64_apic.register_probe_smp_unsupported");
				return false;
			}
			if (!LocalAPIC.TryInspectBootstrap(out var physical, out var pat) ||
				!LocalAPIC.TryInspectMtrr(out var memoryType) ||
				!TryAuditCacheAliases(physical, pat, out var aliases, out var conflicts) ||
				!MtrrVerifier.AreAliasesDefinitelyUncached(memoryType, pat, aliases, conflicts))
			{
				Debug.WriteLine("x64.LocalAPIC: register probe cannot prove uncached aliases");
				Debug.WriteLineM1("E", "memory", "x64_apic.register_probe_cache_unverified");
				return false;
			}

			var mapping = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(physical));
			if (mapping.IsNull || !TryGetPhysicalAddressFromVirtual(mapping, out var mapped) || mapped.ToUInt64() != physical)
			{
				Debug.WriteLineM1("E", "memory", "x64_apic.register_probe_mapping_unavailable");
				return false;
			}

			id = mapping.Load32(0x20);
			version = mapping.Load32(0x30);
			spurious = mapping.Load32(0xF0);
			return LocalAPIC.TryInspectBootstrap(out var afterPhysical, out var afterPat) &&
				afterPhysical == physical && afterPat == pat && LocalAPIC.TryInspectMtrr(out var afterType) &&
				afterType == memoryType && (Native.GetCR3() & PhysicalAddressMask) == rootPhysicalAddress;
		}
		finally
		{
			UnlockMappings(state);
		}
	}

	private static void MapLocked(Pointer virtualAddress, Pointer physicalAddress, bool present)
	{
		if (rootPhysicalAddress == 0)
			Debug.Fatal();
		var address = virtualAddress.ToUInt64();
		var fiveLevelPaging = (Native.GetCR4() & (1UL << 12)) != 0;
		if (!PageMappingVerifier.IsCanonical(address, fiveLevelPaging))
		{
			Debug.WriteLine("x64.PageTable: refusing non-canonical virtual address");
			Debug.WriteLineM1("E", "memory", "x64_page_table.address_noncanonical");
			Debug.Fatal();
		}
		if (!CanChangeBootloaderMapping(virtualAddress, physicalAddress, present))
		{
			Debug.WriteLine("x64.PageTable: refusing to change or alias protected memory");
			Debug.WriteLineM1("E", "memory", "x64_page_table.protected_mapping_conflict");
			Debug.Fatal();
		}

		var levels = fiveLevelPaging ? 5 : 4;
		var tablePhysical = rootPhysicalAddress;

		for (var level = levels; level > 1; level--)
		{
			var table = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(tablePhysical));
			var entryPointer = table + (((address >> (12 + 9 * (level - 1))) & 0x1FF) * 8);
			var entry = entryPointer.Load64();

			if ((entry & Present) == 0)
			{
				var nextTable = AllocateTable();
				entryPointer.Store64(nextTable | Present | ReadWrite);
				entry = nextTable | Present | ReadWrite;
			}
			else if ((entry & LargePage) != 0)
			{
				var nextTable = SplitLargePage(entry, level);
				entry = PageMappingVerifier.SplitParentEntry(nextTable, entry);
				entryPointer.Store64(entry);
			}

			tablePhysical = entry & PhysicalAddressMask;
		}

		var leafTable = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(tablePhysical));
		var leafPointer = leafTable + (((address >> 12) & 0x1FF) * 8);
		if ((leafPointer.Load64() & (Present | Protected)) == Protected)
		{
			Debug.WriteLineM1("E", "memory", "x64_page_table.protected_entry_conflict");
			Debug.Fatal();
		}
		leafPointer.Store64(present ? (physicalAddress.ToUInt64() & PhysicalAddressMask) | Present | ReadWrite : 0);
		TlbShootdown.Invalidate(address, present ? TlbShootdownOperation.Other : TlbShootdownOperation.Unmap);
	}

	internal static bool IsApicRangeProtected(ulong start, ulong size)
	{
		var physical = (ulong)Interlocked.CompareExchange(ref protectedApicPhysical, 0, 0);
		return physical != 0 && BootloaderMemoryRange.OverlapsOrInvalid(start, size, physical, Page.Size);
	}

	internal static bool IsIoApicRangeProtected(ulong start, ulong size)
	{
		var pages = protectedIoApicPages;
		if (pages == null)
			return false;

		for (var index = 0; index < pages.Length; index++)
			if (BootloaderMemoryRange.OverlapsOrInvalid(start, size, pages[index], Page.Size))
				return true;

		return false;
	}

	internal static bool CanChangeBootloaderMapping(Pointer virtualAddress, Pointer physicalAddress, bool present)
	{
		if (!PageMappingVerifier.IsCanonical(virtualAddress.ToUInt64(), (Native.GetCR4() & (1UL << 12)) != 0))
			return false;
		if (!LimineBoot.SmpRequested && Interlocked.CompareExchange(ref protectedApicPhysical, 0, 0) == 0 && protectedIoApicPages == null)
			return true;
		var target = physicalAddress.ToUInt64() & ~0xFFFUL;
		if (present && (IsApicRangeProtected(target, Page.Size) || IsIoApicRangeProtected(target, Page.Size) || (LimineBoot.SmpRequested &&
			(LimineBoot.IsBootloaderMemoryReleaseProtected(new Pointer(target), 1) ||
			 LimineSecondaryProcessors.IsQuarantineRangeProtected(target, Page.Size)))))
			return false;
		if (!TryGetLeaf(virtualAddress.ToUInt64(), out var entry, out var level))
			return true;
		var size = 1UL << (12 + 9 * (level - 1));
		var physicalBase = (entry & PhysicalAddressMask) & ~(size - 1);
		return !IsApicRangeProtected(physicalBase, size) && !IsIoApicRangeProtected(physicalBase, size) && (!LimineBoot.SmpRequested ||
			(!LimineBoot.IsBootloaderRangeProtected(physicalBase, size) &&
			 !LimineSecondaryProcessors.IsQuarantineRangeProtected(physicalBase, size)));
	}

	public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress)
	{
		return TryGetPhysicalAddressFromVirtual(virtualAddress, out var physical) ? physical : Pointer.Zero;
	}

	internal static bool TryGetPhysicalAddressFromVirtual(Pointer virtualAddress, out Pointer physical)
	{
		physical = Pointer.Zero;
		var address = virtualAddress.ToUInt64();
		if (!TryGetLeaf(address, out var entry, out var level))
			return false;

		var pageSize = 1UL << (12 + 9 * (level - 1));
		physical = new Pointer(((entry & PhysicalAddressMask) & ~(pageSize - 1)) | (address & (pageSize - 1)));
		return true;
	}

	internal static bool TryGetUncachedDirectMapping(ulong physicalAddress, ulong pat, out Pointer mapping)
	{
		mapping = Pointer.Zero;
		if ((physicalAddress & 0xFFF) != 0)
			return false;

		var candidate = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(physicalAddress));
		var address = candidate.ToUInt64();
		if (candidate.IsNull || (address & 0xFFF) != 0 || !TryGetLeaf(address, out var entry, out var level) ||
			!PageMappingVerifier.IsUncachedLeaf(entry, level, address, physicalAddress, pat))
			return false;

		mapping = candidate;
		return true;
	}

	internal static bool TryAuditCacheAliases(ulong physicalAddress, ulong pat, out uint aliases, out uint conflicts)
	{
		aliases = 0;
		conflicts = 0;
		if (rootPhysicalAddress == 0 || (physicalAddress & 0xFFFUL) != 0 || physicalAddress > PhysicalAddressMask ||
			(Native.GetCR3() & PhysicalAddressMask) != rootPhysicalAddress)
			return false;

		var remainingTables = 32768u;
		var levels = (Native.GetCR4() & (1UL << 12)) != 0 ? 5 : 4;
		return AuditCacheAliases(rootPhysicalAddress, levels, physicalAddress, pat, ref remainingTables, ref aliases, ref conflicts);
	}

	private static bool AuditCacheAliases(ulong tablePhysical, int level, ulong physicalAddress, ulong pat,
		ref uint remainingTables, ref uint aliases, ref uint conflicts)
	{
		if (remainingTables == 0 || !LimineBoot.TryGetFirmwareRange(tablePhysical, Page.Size, out var table))
			return false;
		remainingTables--;
		for (var index = 0u; index < 512; index++)
		{
			var entry = table.Load64(index * 8);
			if ((entry & Present) == 0)
				continue;
			var large = level > 1 && (entry & LargePage) != 0;
			if (large && level > 3)
				return false;
			if (level == 1 || large)
			{
				if (!PageMappingVerifier.TryClassifyPhysicalLeaf(entry, level, physicalAddress, pat, out var alias, out var uncached))
					return false;
				if (alias)
				{
					aliases++;
					if (!uncached)
						conflicts++;
				}
			}
			else if (!AuditCacheAliases(entry & PhysicalAddressMask, level - 1, physicalAddress, pat,
				ref remainingTables, ref aliases, ref conflicts))
				return false;
		}
		return true;
	}

	internal static bool TryGetPhysicalAliases(Pointer physicalAddress, ulong[] addresses, out int count)
	{
		var state = LockMappings();
		try
		{
			return TryCollectPhysicalAliases(physicalAddress.ToUInt64(), addresses, out count);
		}
		finally
		{
			UnlockMappings(state);
		}
	}

	// The snapshot covers the active root only and is valid only while the caller retains the mapping lock.
	internal static bool TryCollectPhysicalAliases(ulong physicalAddress, ulong[] addresses, out int count)
	{
		count = 0;
		var owner = MappingLockOwner;
		var apicId = (int)((Native.CpuIdRBX(1, 0) >> 24) & 0xFF);
		if (owner == 0 || MappingLockOwnerApicId(owner) != apicId || addresses == null || rootPhysicalAddress == 0 ||
			(physicalAddress & 0xFFFUL) != 0 || physicalAddress > PhysicalAddressMask ||
			(Native.GetCR3() & PhysicalAddressMask) != rootPhysicalAddress)
			return false;

		var levels = (Native.GetCR4() & (1UL << 12)) != 0 ? 5 : 4;
		var remainingTables = 32768u;
		if (CollectPhysicalAliases(rootPhysicalAddress, levels, levels, 0, physicalAddress, addresses, ref count, ref remainingTables))
			return true;

		count = 0;
		return false;
	}

	private static bool CollectPhysicalAliases(ulong tablePhysical, int level, int levels, ulong prefix, ulong physicalAddress,
		ulong[] addresses, ref int count, ref uint remainingTables)
	{
		if (remainingTables == 0 || !LimineBoot.TryGetFirmwareRange(tablePhysical, Page.Size, out var table))
			return false;

		remainingTables--;
		var shift = 12 + 9 * (level - 1);
		for (var index = 0u; index < 512; index++)
		{
			var entry = table.Load64(index * 8);
			var present = (entry & Present) != 0;
			if (!present && (level != 1 || (entry & Protected) == 0))
				continue;

			var address = prefix | ((ulong)index << shift);
			var large = level > 1 && (entry & LargePage) != 0;
			if (large && level > 3)
				return false;

			if (level == 1 || large)
			{
				if (!PageMappingVerifier.TryClassifyPhysicalLeaf(entry | Present, level, physicalAddress, 0, out var alias, out _))
					return false;
				if (!alias)
					continue;
				if (count == addresses.Length)
					return false;

				var pageSize = 1UL << shift;
				var physicalBase = (entry & PhysicalAddressMask) & ~(pageSize - 1);
				address |= physicalAddress - physicalBase;
				var signBit = levels == 5 ? 56 : 47;
				if ((address & (1UL << signBit)) != 0)
					address |= ulong.MaxValue << (signBit + 1);
				addresses[count++] = address;
			}
			else if (!CollectPhysicalAliases(entry & PhysicalAddressMask, level - 1, levels, address, physicalAddress,
				addresses, ref count, ref remainingTables))
				return false;
		}
		return true;
	}

	internal static bool TestCacheAliasAudit()
	{
		var physical = PageFrameAllocator.Allocate(5);
		if (physical.IsNull)
			return false;

		var baseAddress = physical.ToUInt64();
		var tables = LimineBoot.GetVirtualAddressFromPhysical(physical);
		for (var index = 0u; index < 5; index++)
			Page.ClearPage(tables + index * Page.Size);

		var pml5 = tables;
		var pml4 = tables + Page.Size;
		var pdpt = tables + 2 * Page.Size;
		var directory = tables + 3 * Page.Size;
		var leaf = tables + 4 * Page.Size;
		pml5.Store64(0, (baseAddress + Page.Size) | 3UL);
		pml4.Store64(0, (baseAddress + 2 * Page.Size) | 3UL);
		pdpt.Store64(0, (baseAddress + 3 * Page.Size) | 3UL);
		directory.Store64(0, (baseAddress + 4 * Page.Size) | 3UL);
		directory.Store64(8, 0x200000UL | 0x83UL);
		leaf.Store64(0, 0x200000UL | 3UL);
		leaf.Store64(8, 0x200000UL | 0x1BUL);

		const ulong target = 0x200000UL;
		const ulong pat = 0x0606060606060606UL & ~(0xFFUL << 24);
		var budget = 32u;
		var aliases = 0u;
		var conflicts = 0u;
		var valid = AuditCacheAliases(baseAddress + Page.Size, 4, target, pat, ref budget, ref aliases, ref conflicts) &&
			aliases == 3 && conflicts == 2;
		pml5.Store64(8, (baseAddress + Page.Size) | 3UL);
		budget = 32;
		aliases = 0;
		conflicts = 0;
		valid &= AuditCacheAliases(baseAddress, 5, target, pat, ref budget, ref aliases, ref conflicts) &&
			aliases == 6 && conflicts == 4;
		var paths = new ulong[6];
		var pathCount = 0;
		budget = 32;
		valid &= CollectPhysicalAliases(baseAddress, 5, 5, 0, target, paths, ref pathCount, ref budget) &&
			pathCount == 6 && paths[0] == 0 && paths[1] == Page.Size && paths[2] == 0x200000UL &&
			paths[3] == (1UL << 48) && paths[4] == (1UL << 48) + Page.Size && paths[5] == (1UL << 48) + 0x200000UL;
		pathCount = 0;
		budget = 32;
		valid &= !CollectPhysicalAliases(baseAddress, 5, 5, 0, target, new ulong[5], ref pathCount, ref budget);
		leaf.Store64(0, target | Protected);
		pathCount = 0;
		budget = 32;
		valid &= CollectPhysicalAliases(baseAddress + Page.Size, 4, 4, 0, target, paths, ref pathCount, ref budget) &&
			pathCount == 3 && paths[0] == 0;
		leaf.Store64(0, target | 3UL);
		pml4.Store64(256 * 8, (baseAddress + 2 * Page.Size) | 3UL);
		pathCount = 0;
		budget = 32;
		valid &= CollectPhysicalAliases(baseAddress + Page.Size, 4, 4, 0, target, paths, ref pathCount, ref budget) &&
			pathCount == 6 && paths[3] == 0xFFFF800000000000UL;
		pml4.Store64(256 * 8, 0UL);
		pml5.Store64(256 * 8, (baseAddress + Page.Size) | 3UL);
		pathCount = 0;
		budget = 32;
		var highPaths = new ulong[9];
		valid &= CollectPhysicalAliases(baseAddress, 5, 5, 0, target, highPaths, ref pathCount, ref budget) &&
			pathCount == 9 && highPaths[6] == 0xFF00000000000000UL;
		pml5.Store64(256 * 8, 0UL);
		pathCount = 0;
		budget = 32;
		valid &= CollectPhysicalAliases(baseAddress + Page.Size, 4, 4, 0, target + Page.Size, paths, ref pathCount, ref budget) &&
			pathCount == 1 && paths[0] == 0x201000UL;
		var actualPaths = new ulong[64];
		var actualCount = 0;
		valid &= !TryCollectPhysicalAliases(baseAddress, actualPaths, out actualCount) && actualCount == 0;
		var mappingState = LockMappings();
		try
		{
			var collected = TryCollectPhysicalAliases(baseAddress, actualPaths, out actualCount);
			var foundDirect = false;
			for (var index = 0; index < actualCount; index++)
				foundDirect |= actualPaths[index] == tables.ToUInt64();
			valid &= collected && foundDirect;
		}
		finally
		{
			UnlockMappings(mappingState);
		}
		budget = 1;
		aliases = 0;
		conflicts = 0;
		valid &= !AuditCacheAliases(baseAddress, 5, target, pat, ref budget, ref aliases, ref conflicts);
		directory.Store64(8, 0UL);
		leaf.Store64(0, 0UL);
		budget = 32;
		aliases = 0;
		conflicts = 0;
		valid &= AuditCacheAliases(baseAddress + Page.Size, 4, target, pat, ref budget, ref aliases, ref conflicts) &&
			aliases == 1 && conflicts == 0;
		budget = 32;
		aliases = 0;
		conflicts = 0;
		valid &= AuditCacheAliases(baseAddress + Page.Size, 4, target + Page.Size, pat, ref budget, ref aliases, ref conflicts) &&
			aliases == 0 && conflicts == 0;
		pml4.Store64(0, 3UL);
		budget = 32;
		valid &= !AuditCacheAliases(baseAddress + Page.Size, 4, target, pat, ref budget, ref aliases, ref conflicts);
		pml4.Store64(0, 0x83UL);
		budget = 32;
		valid &= !AuditCacheAliases(baseAddress + Page.Size, 4, target, pat, ref budget, ref aliases, ref conflicts);
		PageFrameAllocator.Release(physical, 5);
		return valid;
	}

	internal static bool TestLargePageSplitting()
	{
		const ulong physicalBase = 0x40000000UL;
		const ulong flags = (1UL << 63) | (5UL << 59) | (1UL << 54) | 0x17FUL;
		for (var level = 2; level <= 3; level++)
		{
			for (var pat = 0; pat <= 1; pat++)
			{
				var entry = physicalBase | flags | LargePage | (pat != 0 ? 1UL << 12 : 0);
				var expectedFlags = flags | (level == 3 ? LargePage : 0) |
					(pat != 0 ? 1UL << (level == 3 ? 12 : 7) : 0);
				var childSize = level == 3 ? 0x200000UL : 0x1000UL;
				var table = SplitLargePage(entry, level);
				var tableVirtual = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(table));
				var valid = true;
				for (var index = 0UL; index < 512; index++)
					valid &= (tableVirtual + index * 8).Load64() == ((physicalBase + index * childSize) | expectedFlags);
				PageFrameAllocator.Release(new Pointer(table), 1);
				if (!valid)
					return false;
			}
		}
		return true;
	}

	internal static bool IsWritableRange(Pointer virtualAddress, uint size)
	{
		var address = virtualAddress.ToUInt64();
		if (size == 0 || address > ulong.MaxValue - (size - 1))
			return false;

		var last = (address + size - 1) & ~0xFFFUL;
		for (var page = address & ~0xFFFUL; ; page += 0x1000)
		{
			if (!TryGetLeaf(page, out _, out _, out var writable, out _) || !writable)
				return false;
			if (page == last)
				return true;
		}
	}

	internal static bool IsExecutableAddress(Pointer virtualAddress)
		=> TryGetLeaf(virtualAddress.ToUInt64(), out _, out _, out _, out var executable) && executable;

	private static bool TryGetLeaf(ulong address, out ulong entry, out int leafLevel)
		=> TryGetLeaf(address, out entry, out leafLevel, out _, out _);

	private static bool TryGetLeaf(ulong address, out ulong entry, out int leafLevel, out bool writable, out bool executable)
	{
		entry = 0;
		leafLevel = 0;
		writable = true;
		executable = true;
		if (rootPhysicalAddress == 0)
			return false;

		var fiveLevelPaging = (Native.GetCR4() & (1UL << 12)) != 0;
		if (!PageMappingVerifier.IsCanonical(address, fiveLevelPaging))
			return false;

		var levels = fiveLevelPaging ? 5 : 4;
		var tablePhysical = rootPhysicalAddress;
		for (var level = levels; level > 0; level--)
		{
			var table = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(tablePhysical));
			if (table.IsNull)
				return false;
			entry = (table + (((address >> (12 + 9 * (level - 1))) & 0x1FF) * 8)).Load64();
			if ((entry & Present) == 0)
				return false;
			writable &= PageMappingVerifier.AllowsWrite(entry);
			executable &= PageMappingVerifier.AllowsExecute(entry);

			var large = level > 1 && (entry & LargePage) != 0;
			if (large && level > 3)
				return false;
			if (level == 1 || large)
			{
				leafLevel = level;
				return true;
			}
			tablePhysical = entry & PhysicalAddressMask;
		}
		return false;
	}

	private static ulong AllocateTable()
	{
		var page = PageFrameAllocator.Allocate();
		if (page.IsNull)
		{
			Debug.WriteLineM1("E", "memory", "x64_page_table.allocation_failed");
			Debug.Fatal();
		}

		var mapped = LimineBoot.GetVirtualAddressFromPhysical(page);
		Page.ClearPage(mapped);
		return page.ToUInt64();
	}

	private static ulong SplitLargePage(ulong entry, int level)
	{
		if (level is not (2 or 3))
		{
			Debug.WriteLineM1("E", "memory", "x64_page_table.large_page_level_unsupported");
			Debug.Fatal();
		}

		var table = AllocateTable();
		var tableVirtual = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(table));
		for (var index = 0UL; index < 512; index++)
			(tableVirtual + index * 8).Store64(PageMappingVerifier.SplitChildEntry(entry, level, index));

		return table;
	}
}
