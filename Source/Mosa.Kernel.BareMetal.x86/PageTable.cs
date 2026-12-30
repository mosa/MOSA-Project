// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// Page Table
/// </summary>
[Mosa.Runtime.NoSafePoint]
internal static class PageTable
{
	public static Pointer PageDirectory;
	public static Pointer PageTables;
	public static GDT GDTTable;

	private static Pointer localApicMapping;
	private static Pointer microvmIoApicMapping;
	private static Pointer[] ioApicMappings;
	private static bool localApicMappingVerified;
	private static bool trampolineMappingsProtected;
	private static bool startupMappingsProtected;
	private static bool zeroPageProtected;
	private static int mappingLock;
	private static Pointer faultScratchPage;
	private static Pointer faultMetadataStart;
	private static uint faultMetadataSize;
	private static bool faultMappingsProtected;

	#region Constants

	private static class Constant
	{
		public const uint Present = 0x01;
		public const uint ReadWrite = 0x02;
		public const uint UserSupervisor = 0x04;
		public const uint WriteThrough = 0x08;
		public const uint CacheDisable = 1 << 4;
		public const uint Accessed = 1 << 5;
		public const uint Dirty = 1 << 6;
		public const uint Protected = 1 << 9;
	}

	#endregion Constants

	public const uint PageTableCount = 1024;
	public const uint IdentityPages = 32768; // 128MB

	public static void Setup()
	{
		Debug.WriteLineM1("D", "memory", "x86_page_table.setup.begin");

		GDTTable.Setup();
		PageDirectory = PageFrameAllocator.Allocate();
		PageTables = PageFrameAllocator.Allocate(PageTableCount);

		Debug.WriteLineM1("D", "memory", "x86_page_table.directory", "address", PageDirectory);
		Debug.WriteLineM1("D", "memory", "x86_page_table.tables", "address", PageTables);

		Debug.WriteLineM1("D", "memory", "x86_page_table.setup.complete");
	}

	public static void Initialize()
	{
		Debug.WriteLineM1("D", "memory", "x86_page_table.initialize.begin");

		// Setup Page Directory
		Debug.WriteLineM1("D", "memory", "x86_page_table.directory.initializing");
		for (var index = 0u; index < PageTableCount; index++)
		{
			PageDirectory.Store32(index << 2, (PageTables.ToUInt32() + index * Page.Size) | Constant.Present | Constant.ReadWrite | Constant.UserSupervisor);
		}

		Debug.WriteLineM1("D", "memory", "x86_page_table.entries.clearing");
		PageTables.Clear(PageTableCount * Page.Size);

		// Setup Identity Pages
		Debug.WriteLineM1("D", "memory", "x86_page_table.identity.initializing");
		MapIdentityPages(PageTables, PageTableCount);
		MapIdentityPages(PageDirectory, 1);

		MapIdentityPages(Pointer.Zero, IdentityPages);
		RestrictTrampolinePageToSupervisor();
		trampolineMappingsProtected = true;
		MapLocalApic();
		MapMicrovmIoApic();
		MapFirmwareIoApics();
		if (!BootClock.Address.IsNull)
		{
			var address = BootClock.Address.ToUInt32();
			PageTables.Store32(address >> 10, address | Constant.Present | Constant.ReadWrite | Constant.WriteThrough | Constant.CacheDisable);
		}

		Debug.WriteLineM1("D", "memory", "x86_page_table.initialize.complete");
	}

	private static void RestrictTrampolinePageToSupervisor()
	{
		RestrictTrampolineCandidate(ProcessorTopology.TrampolinePage);
		for (var index = 0; index < ProcessorTopology.Count; index++)
			RestrictTrampolineCandidate(ProcessorTopology.GetTrampolineCandidate(index));
	}

	private static void RestrictTrampolineCandidate(Pointer candidate)
	{
		if (candidate.IsNull)
			return;

		var offset = candidate.ToUInt32() >> 10;
		PageTables.Store32(offset, PageTables.Load32(offset) & ~Constant.UserSupervisor);
	}

	private static void MapLocalApic()
	{
		const uint patFeature = 1u << 16;
		const uint ia32Pat = 0x277;
		const uint reservedVirtualStart = 0xF0000000;

		localApicMapping = Pointer.Zero;
		localApicMappingVerified = false;
		if (!ProcessorTopology.HasBootstrapApicId)
		{
			if (MicrovmInterruptController.IsSupportedProfile && TryMapMicrovmLocalApic(out var microvmAddress))
			{
				localApicMapping = microvmAddress;
				Debug.WriteLineM1Hex("I", "memory", "x86_apic.microvm_mapped", "address", microvmAddress.ToUInt64());
				return;
			}
			Debug.WriteLineM1("W", "memory", "x86_apic.bsp_unidentified");
			return;
		}

		var address = (uint)ProcessorTopology.LocalApicAddress;
		if (address < reservedVirtualStart || address / Page.Size < PageFrameAllocator.TotalPages)
		{
			Debug.WriteLineM1("E", "memory", "x86_apic.address_conflict");
			return;
		}

		var offset = address >> 10;
		if (PageTables.Load32(offset) != 0)
		{
			Debug.WriteLineM1("E", "memory", "x86_apic.address_already_mapped");
			return;
		}

		// PCD=1, PWT=1 selects PAT entry 3; it must describe uncacheable memory.
		if ((Native.CpuIdEDX(1, 0) & patFeature) != 0 && ((MSR.GetMSR(ia32Pat) >> 24) & 0xFF) != 0)
		{
			Debug.WriteLineM1("E", "memory", "x86_apic.uncacheable_pat_required");
			return;
		}

		PageTables.Store32(offset, address | Constant.Present | Constant.ReadWrite | Constant.WriteThrough | Constant.CacheDisable);
		localApicMapping = new Pointer(address);
	}

	private static bool TryMapMicrovmLocalApic(out Pointer mapping)
	{
		mapping = Pointer.Zero;
		if (!LocalAPIC.CheckAPIC() || !MSR.HasMSR())
			return false;
		var apicBase = MSR.GetMSR(LocalAPIC.IA32_APIC_BASE_MSR);
		const ulong addressMask = 0xFFFFF000UL;
		if ((apicBase & LocalAPIC.IA32_APIC_BASE_MSR_X2APIC) != 0 || (apicBase >> 32) != 0)
			return false;
		var address = apicBase & addressMask;
		if (address > uint.MaxValue || !TryMapApicDevicePage((uint)address, out mapping))
			return false;
		return true;
	}

	private static void MapMicrovmIoApic()
	{
		microvmIoApicMapping = Pointer.Zero;
		if (!MicrovmInterruptController.IsSupportedProfile)
			return;
		const uint address = 0xFEC00000;
		if (TryMapApicDevicePage(address, out var mapping))
			microvmIoApicMapping = mapping;
	}

	private static void MapFirmwareIoApics()
	{
		ioApicMappings = null;
		var inventory = AcpiProcessorDiscovery.Inventory;
		if (MicrovmInterruptController.IsSupportedProfile || inventory == null || inventory.IoApics.Length == 0)
			return;

		var mappings = new Pointer[inventory.IoApics.Length];
		for (var index = 0; index < mappings.Length; index++)
		{
			var address = inventory.IoApics[index].Address;
			if ((!BootClock.Address.IsNull && (BootClock.Address.ToUInt32() & 0xFFFFF000u) == address) ||
				!TryMapApicDevicePage(address, out mappings[index]))
			{
				for (var previous = 0; previous < index; previous++)
					PageTables.Store32(mappings[previous].ToUInt32() >> 10, 0);

				Debug.WriteLineM1("E", "memory", "x86_ioapic.mapping_failed", "index", (ulong)index);
				return;
			}
		}

		ioApicMappings = mappings;
		Debug.WriteLineM1("I", "memory", "x86_ioapic.mappings_prepared", "count", (ulong)mappings.Length);
	}

	private static bool TryMapApicDevicePage(uint address, out Pointer mapping)
	{
		mapping = Pointer.Zero;
		const uint patFeature = 1u << 16;
		const uint ia32Pat = 0x277;
		if (address < 0xF0000000u || address / Page.Size < PageFrameAllocator.TotalPages)
			return false;
		var offset = address >> 10;
		if (PageTables.Load32(offset) != 0)
			return false;
		// PCD=1, PWT=1 selects PAT entry 3; require uncacheable memory.
		if ((Native.CpuIdEDX(1, 0) & patFeature) != 0 && ((MSR.GetMSR(ia32Pat) >> 24) & 0xFF) != 0)
			return false;
		const uint flags = Constant.Present | Constant.ReadWrite | Constant.WriteThrough | Constant.CacheDisable;
		PageTables.Store32(offset, address | flags);
		if (PageTables.Load32(offset) != (address | flags))
		{
			PageTables.Store32(offset, 0);
			return false;
		}
		mapping = new Pointer(address);
		return true;
	}

	private static void MapIdentityPages(Pointer start, uint pages)
	{
		Debug.WriteLineM1("T", "memory", "x86_page_table.identity.begin");
		Debug.WriteLineM1("T", "memory", "x86_page_table.identity.start", "address", start);

		var startAddress = start.ToUInt64();
		var byteCount = (ulong)pages * Page.Size;
		if (pages == 0 || startAddress > ulong.MaxValue - byteCount || startAddress + byteCount > BootPhysicalRange.X86AddressSpaceSize)
			Debug.Fatal();
		var end = startAddress + byteCount;

		Debug.WriteLineM1Hex("T", "memory", "x86_page_table.identity.end", "address", end);

		for (var offset = 0UL; offset < byteCount; offset += Page.Size)
		{
			var page = new Pointer(startAddress + offset);
			MapVirtualAddressToPhysical(page, page, true);
		}

		Debug.WriteLineM1("T", "memory", "x86_page_table.identity.complete");
	}

	/// <exclude />
	public static void Enable()
	{
		Debug.WriteLineM1("D", "memory", "x86_page_table.enable.begin");

		// Set CR3 register on processor - sets page directory
		Native.SetCR3(PageDirectory.ToUInt32());

		// Set CR0 register on processor - turns on virtual memory
		Native.SetCR0(Native.GetCR0() | 0x80000000);

		VerifyTrampolinePageMapping();

		if (!localApicMapping.IsNull)
		{
			var id = localApicMapping.Load32(0x20) >> 24;
			var microvmFallback = MicrovmInterruptController.IsSupportedProfile;
			if (microvmFallback || id == ProcessorTopology.BootstrapApicId)
			{
				localApicMappingVerified = true;
				Debug.WriteLineM1("I", "memory", "x86_apic.mapping_verified", "apic_id", (ulong)id);
				LocalAPIC.InspectBootstrap();
				if (microvmFallback)
				{
					if (!LocalAPIC.SetupMicrovm(localApicMapping) || !MicrovmInterruptController.TryPrepare(microvmIoApicMapping, id))
					{
						MicrovmInterruptController.Reset();
						LocalAPIC.RollbackMicrovm();
						localApicMappingVerified = false;
						localApicMapping = Pointer.Zero;
						microvmIoApicMapping = Pointer.Zero;
						Debug.WriteLineM1("E", "interrupt", "microvm.setup_failed");
						Debug.Fatal();
					}
				}
				else
					LocalAPIC.Setup(localApicMapping);
			}
			else
			{
				PageTables.Store32(localApicMapping.ToUInt32() >> 10, 0);
				Native.SetCR3(PageDirectory.ToUInt32());
				localApicMapping = Pointer.Zero;
				Debug.WriteLineM1("E", "memory", "x86_apic.mapping_id_mismatch");
			}
		}

		Debug.WriteLineM1("I", "memory", "x86_page_table.enable.complete");
	}

	private static void VerifyTrampolinePageMapping()
	{
		var verified = VerifyTrampolineCandidate(ProcessorTopology.TrampolinePage);
		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			var candidate = ProcessorTopology.GetTrampolineCandidate(index);
			if (!candidate.IsNull && candidate != ProcessorTopology.TrampolinePage && !VerifyTrampolineCandidate(candidate))
				verified = false;
		}

		ProcessorTopology.SetTrampolinePageMappingVerified(verified);
	}

	private static bool VerifyTrampolineCandidate(Pointer candidate)
	{
		if (!IsTrampolineCandidateMappingVerified(candidate))
		{
			if (!candidate.IsNull)
				Debug.WriteLineM1("E", "memory", "x86_page_table.trampoline_unverified", "address", candidate);
			return false;
		}

		Debug.WriteLineM1("D", "memory", "x86_page_table.trampoline_verified", "address", candidate);
		return true;
	}

	internal static bool IsTrampolineCandidateMappingVerified(Pointer candidate)
	{
		return StartupMappingVerifier.IsTrampolineMappingVerified(PageDirectory, PageTables, candidate.ToUInt32(),
			Native.GetCR0(), Native.GetCR3(), Native.GetCR4());
	}

	internal static bool IsStartupRangeIdentityMapped(Pointer start, uint size)
	{
		return !PageTables.IsNull &&
			StartupMappingVerifier.IsSupportedPagingMode(Native.GetCR0(), Native.GetCR3(), Native.GetCR4(), PageDirectory.ToUInt32()) &&
			StartupMappingVerifier.IsWritableIdentityRange(PageDirectory, PageTables, start.ToUInt32(), size);
	}

	internal static bool IsWritableIdentityRange(Pointer start, uint size)
	{
		if (PageTables.IsNull || start.ToUInt64() > uint.MaxValue || size == 0 || start.ToUInt64() + size > 0x100000000UL)
			return false;
		return StartupMappingVerifier.IsSupportedPagingMode(Native.GetCR0(), Native.GetCR3(), Native.GetCR4(), PageDirectory.ToUInt32()) &&
			StartupMappingVerifier.IsWritableIdentityRange(PageDirectory, PageTables, start.ToUInt32(), size);
	}

	internal static bool HasNoStartupAliases(Pointer trampoline, Pointer handoff, Pointer stack)
		=> StartupMappingVerifier.HasNoStartupAliases(PageDirectory, PageTables, trampoline.ToUInt32(), handoff.ToUInt32(), stack.ToUInt32());

	internal static void ProtectStartupMappings() => startupMappingsProtected = true;

	internal static bool IsStartupFrameReleaseProtected(Pointer address, uint count)
	{
		var frame = address.ToUInt32();
		if (StartupMappingVerifier.OverlapsFrames(ProcessorTopology.TrampolinePage.ToUInt32(), Page.Size, frame, count))
			return true;

		if ((startupMappingsProtected || faultMappingsProtected) &&
			(StartupMappingVerifier.OverlapsFrames(PageDirectory.ToUInt32(), Page.Size, frame, count) ||
			StartupMappingVerifier.OverlapsFrames(PageTables.ToUInt32(), PageTableCount * Page.Size, frame, count)))
			return true;

		if (faultMappingsProtected && StartupMappingVerifier.OverlapsFrames(faultMetadataStart.ToUInt32(), faultMetadataSize, frame, count))
			return true;

		if (ioApicMappings != null)
		{
			for (var index = 0; index < ioApicMappings.Length; index++)
				if (StartupMappingVerifier.OverlapsFrames(ioApicMappings[index].ToUInt32(), Page.Size, frame, count))
					return true;
		}

		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			if (StartupMappingVerifier.OverlapsFrames(ProcessorTopology.GetTrampolineCandidate(index).ToUInt32(), Page.Size, frame, count) ||
				(startupMappingsProtected &&
				(StartupMappingVerifier.OverlapsFrames(ProcessorTopology.GetStartupHandoff(index).ToUInt32(), ApStartup.HandoffSize, frame, count) ||
				StartupMappingVerifier.OverlapsFrames(ProcessorTopology.GetStartupStack(index).ToUInt32(), ApStartup.StackSize, frame, count))))
				return true;
		}

		return false;
	}

	internal static bool TryGetVerifiedLocalApicMapping(out Pointer mapping)
	{
		const uint addressMask = 0xFFFFF000u;
		const uint pagingEnabled = 1u << 31;
		const uint largePage = 1u << 7;
		const uint pageFlags = Constant.Present | Constant.ReadWrite | Constant.WriteThrough | Constant.CacheDisable;
		const uint relevantFlags = pageFlags | Constant.UserSupervisor | largePage;

		mapping = Pointer.Zero;
		if (!localApicMappingVerified || localApicMapping.IsNull || (Native.GetCR0() & pagingEnabled) == 0 ||
			(Native.GetCR3() & addressMask) != PageDirectory.ToUInt32())
			return false;

		var address = localApicMapping.ToUInt32();
		var directoryEntry = PageDirectory.Load32((address >> 22) << 2);
		var expectedTable = PageTables.ToUInt32() + ((address >> 22) * Page.Size);
		if ((directoryEntry & (addressMask | Constant.Present | largePage)) != (expectedTable | Constant.Present))
			return false;

		var entry = PageTables.Load32(address >> 10);
		if ((entry & (addressMask | relevantFlags)) != (address | pageFlags))
			return false;

		mapping = localApicMapping;
		return true;
	}

	internal static bool TryGetVerifiedIoApicMapping(int index, out Pointer mapping)
	{
		const uint addressMask = 0xFFFFF000u;
		const uint pageFlags = Constant.Present | Constant.ReadWrite | Constant.WriteThrough | Constant.CacheDisable;
		const uint relevantFlags = pageFlags | Constant.UserSupervisor | (1u << 7);
		mapping = Pointer.Zero;
		if (ioApicMappings == null || index < 0 || index >= ioApicMappings.Length ||
			(Native.GetCR0() & 0x80000000u) == 0 || (Native.GetCR3() & addressMask) != PageDirectory.ToUInt32())
			return false;

		var address = ioApicMappings[index].ToUInt32();
		var expectedTable = PageTables.ToUInt32() + ((address >> 22) * Page.Size);
		var directory = PageDirectory.Load32((address >> 22) << 2);
		var entry = PageTables.Load32(address >> 10);
		if ((directory & (addressMask | Constant.Present | (1u << 7))) != (expectedTable | Constant.Present) ||
			(entry & (addressMask | relevantFlags)) != (address | pageFlags) ||
			((Native.CpuIdEDX(1, 0) & (1u << 16)) != 0 && ((MSR.GetMSR(0x277) >> 24) & 0xFF) != 0))
			return false;

		mapping = ioApicMappings[index];
		return true;
	}

	public static ulong FindAvailableVirtualPage(ulong startPage, uint count, ulong maximumPage)
	{
		var interruptState = TlbShootdown.Enter();
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
			TlbShootdown.ServicePending();
		try
		{
			if (PageDirectory.IsNull || PageTables.IsNull || count == 0 || startPage > uint.MaxValue || maximumPage >= uint.MaxValue)
				Debug.Fatal();

			var candidate = startPage;
			while (candidate < maximumPage && count <= maximumPage - candidate)
			{
				var found = true;
				for (var offset = 0u; offset < count; offset++)
				{
					var page = candidate + offset;
					var address = page * Page.Size;
					var directoryIndex = (uint)address >> 22;
					var directoryEntry = PageDirectory.Load32(directoryIndex << 2);
					if (!PageTableMappingRules.IsPresentPageDirectoryEntry(directoryEntry))
						continue;

					var expectedTable = PageTables.ToUInt32() + directoryIndex * Page.Size;
					const uint relevantFlags = Constant.Present | Constant.ReadWrite | Constant.WriteThrough | Constant.CacheDisable | (1u << 7);
					if ((directoryEntry & (0xFFFFF000u | relevantFlags)) != (expectedTable | Constant.Present | Constant.ReadWrite))
					{
						Debug.WriteLine("x86.PageTable: invalid page-directory entry during virtual range scan");
						Debug.Fatal();
					}

					if (PageTableMappingRules.IsOccupiedPageEntry(PageTables.Load32((uint)address >> 10)))
					{
						candidate = page + 1;
						found = false;
						break;
					}
				}
				if (found)
					return candidate;
			}
			return maximumPage + 1;
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			TlbShootdown.Exit(interruptState);
		}
	}

	public static void MapDevicePage(Pointer virtualAddress, Pointer physicalAddress)
	{
		const uint patFeature = 1u << 16;
		const uint ia32Pat = 0x277;
		const uint addressMask = 0xFFFFF000u;
		const uint largePage = 1u << 7;
		const uint deviceFlags = Constant.Present | Constant.ReadWrite | Constant.WriteThrough | Constant.CacheDisable;
		if ((virtualAddress.ToUInt32() & (Page.Size - 1)) != 0 || (physicalAddress.ToUInt32() & (Page.Size - 1)) != 0)
			throw new System.ArgumentException("Device mappings require page-aligned addresses");

		// PCD=1, PWT=1 selects PAT entry 3. Never silently fall back to a
		// cacheable or write-combining mapping for device registers.
		if ((Native.CpuIdEDX(1, 0) & patFeature) != 0 && ((MSR.GetMSR(ia32Pat) >> 24) & 0xFF) != 0)
			throw new System.InvalidOperationException("Device mapping requires an uncacheable PAT entry");

		var interruptState = TlbShootdown.Enter();
		var modified = false;
		var error = 0;
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
			TlbShootdown.ServicePending();
		try
		{
			var virtualPage = virtualAddress.ToUInt32();
			var physicalPage = physicalAddress.ToUInt32();
			var directoryIndex = virtualPage >> 22;
			var directoryEntry = PageDirectory.Load32(directoryIndex << 2);
			var expectedTable = PageTables.ToUInt32() + directoryIndex * Page.Size;
			if ((directoryEntry & (addressMask | Constant.Present | largePage)) != (expectedTable | Constant.Present))
				error = 1;
			else if (IsProtectedDevicePage(virtualPage, physicalPage))
				error = 2;
			else
			{
				var offset = virtualPage >> 10;
				var existing = PageTables.Load32(offset);
				if (existing != 0 && existing != (physicalPage | deviceFlags))
					error = 3;
				else
				{
					PageTables.Store32(offset, physicalPage | deviceFlags);
					modified = true;
					var installed = PageTables.Load32(offset);
					if ((installed & (addressMask | deviceFlags | Constant.UserSupervisor)) != (physicalPage | deviceFlags) ||
						GetPhysicalAddressFromVirtual(virtualAddress) != physicalAddress)
					{
						PageTables.Store32(offset, existing);
						error = 4;
					}
				}
			}
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			if (modified && (Native.GetCR0() & 0x80000000u) != 0)
				TlbShootdown.Invalidate();
			TlbShootdown.Exit(interruptState);
		}

		if (error != 0)
			throw new System.InvalidOperationException("Device page mapping failed with status " + error);
	}

	private static bool IsProtectedDevicePage(uint virtualPage, uint physicalPage)
	{
		if (zeroPageProtected && virtualPage == 0)
			return true;
		if (StartupMappingVerifier.ContainsPage(GC.GCPollPage.Address, GC.GCPollPage.Size, virtualPage) ||
			StartupMappingVerifier.ContainsPage(GC.GCPollPage.Address, GC.GCPollPage.Size, physicalPage))
			return true;
		if (OverlapsKernelOwnedRange(Platform.GetBootReservedRegion(), virtualPage, physicalPage) ||
			OverlapsKernelOwnedRange(Platform.GetInitialGCMemoryPool(), virtualPage, physicalPage))
			return true;
		for (var index = 0u; index < BootMemory.BootMemoryMap.GetBootMemoryMapEntryCount(); index++)
		{
			var entry = BootMemory.BootMemoryMap.GetBootMemoryMapEntry(index);
			if (entry.Type == BootMemory.BootMemoryType.Kernel && OverlapsKernelOwnedRange(
				new AddressRange(entry.StartAddress.ToUInt64(), entry.Size), virtualPage, physicalPage))
				return true;
		}
		if (!localApicMapping.IsNull && (virtualPage == localApicMapping.ToUInt32() || physicalPage == localApicMapping.ToUInt32()))
			return true;
		if (!microvmIoApicMapping.IsNull && (virtualPage == microvmIoApicMapping.ToUInt32() || physicalPage == microvmIoApicMapping.ToUInt32()))
			return true;
		if (ioApicMappings != null)
		{
			for (var index = 0; index < ioApicMappings.Length; index++)
				if (virtualPage == ioApicMappings[index].ToUInt32() || physicalPage == ioApicMappings[index].ToUInt32())
					return true;
		}
		if (!BootClock.Address.IsNull && (virtualPage == (BootClock.Address.ToUInt32() & 0xFFFFF000u) || physicalPage == (BootClock.Address.ToUInt32() & 0xFFFFF000u)))
			return true;
		if (StartupMappingVerifier.ContainsPage(PageDirectory.ToUInt32(), Page.Size, virtualPage) ||
			StartupMappingVerifier.ContainsPage(PageDirectory.ToUInt32(), Page.Size, physicalPage) ||
			StartupMappingVerifier.ContainsPage(PageTables.ToUInt32(), PageTableCount * Page.Size, virtualPage) ||
			StartupMappingVerifier.ContainsPage(PageTables.ToUInt32(), PageTableCount * Page.Size, physicalPage))
			return true;
		if (!faultScratchPage.IsNull && (virtualPage == faultScratchPage.ToUInt32() || physicalPage == faultScratchPage.ToUInt32()))
			return true;
		if (faultMappingsProtected && (StartupMappingVerifier.ContainsPage(faultMetadataStart.ToUInt32(), faultMetadataSize, virtualPage) ||
			StartupMappingVerifier.ContainsPage(faultMetadataStart.ToUInt32(), faultMetadataSize, physicalPage)))
			return true;

		if (StartupMappingVerifier.ContainsPage(ProcessorTopology.TrampolinePage.ToUInt32(), Page.Size, virtualPage) ||
			StartupMappingVerifier.ContainsPage(ProcessorTopology.TrampolinePage.ToUInt32(), Page.Size, physicalPage))
			return true;
		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			var candidate = ProcessorTopology.GetTrampolineCandidate(index).ToUInt32();
			if (StartupMappingVerifier.ContainsPage(candidate, Page.Size, virtualPage) || StartupMappingVerifier.ContainsPage(candidate, Page.Size, physicalPage))
				return true;
			if (!startupMappingsProtected)
				continue;
			if (StartupMappingVerifier.ContainsPage(ProcessorTopology.GetStartupHandoff(index).ToUInt32(), ApStartup.HandoffSize, virtualPage) ||
				StartupMappingVerifier.ContainsPage(ProcessorTopology.GetStartupHandoff(index).ToUInt32(), ApStartup.HandoffSize, physicalPage) ||
				StartupMappingVerifier.ContainsPage(ProcessorTopology.GetStartupStack(index).ToUInt32(), ApStartup.StackSize, virtualPage) ||
				StartupMappingVerifier.ContainsPage(ProcessorTopology.GetStartupStack(index).ToUInt32(), ApStartup.StackSize, physicalPage))
				return true;
		}
		return false;
	}

	private static bool OverlapsKernelOwnedRange(AddressRange range, uint virtualPage, uint physicalPage)
	{
		var start = range.Address.ToUInt64();
		if (range.Size == 0 || start > ulong.MaxValue - range.Size)
			return true;
		var end = start + range.Size;
		return (ulong)virtualPage < end && start < (ulong)virtualPage + Page.Size ||
			(ulong)physicalPage < end && start < (ulong)physicalPage + Page.Size;
	}

	public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true)
	{
		var interruptState = TlbShootdown.Enter();
		var modified = false;
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
		{
			TlbShootdown.ServicePending();
		}

		try
		{
			const uint addressMask = 0xFFFFF000u;
			var virtualPage = virtualAddress.ToUInt32() & addressMask;
			var physicalPage = physicalAddress.ToUInt32() & addressMask;

			if (zeroPageProtected && virtualPage == 0 && present)
			{
				Debug.WriteLineM1("E", "memory", "x86_page_table.null_mapping_conflict");
				Debug.Fatal();
			}

			if (trampolineMappingsProtected)
			{
				var isTrampolineIdentity = CheckTrampolineMapping(ProcessorTopology.TrampolinePage, virtualPage, physicalPage, present);
				for (var index = 0; index < ProcessorTopology.Count; index++)
					isTrampolineIdentity |= CheckTrampolineMapping(ProcessorTopology.GetTrampolineCandidate(index), virtualPage, physicalPage, present);

				if (isTrampolineIdentity)
					return;
			}

			if (faultMappingsProtected)
			{
				if (virtualPage == faultScratchPage.ToUInt32())
				{
					Debug.WriteLineM1("E", "memory", "x86_page_table.fault_scratch_conflict");
					Debug.Fatal();
				}

				var isFaultIdentity = CheckStartupMapping(PageDirectory, Page.Size, virtualPage, physicalPage, present);
				isFaultIdentity |= CheckStartupMapping(PageTables, PageTableCount * Page.Size, virtualPage, physicalPage, present);
				isFaultIdentity |= CheckStartupMapping(faultMetadataStart, faultMetadataSize, virtualPage, physicalPage, present);
				if (isFaultIdentity)
					return;
			}

			if (startupMappingsProtected)
			{
				var isStartupIdentity = CheckStartupMapping(PageDirectory, Page.Size, virtualPage, physicalPage, present);
				isStartupIdentity |= CheckStartupMapping(PageTables, PageTableCount * Page.Size, virtualPage, physicalPage, present);
				for (var index = 0; index < ProcessorTopology.Count; index++)
				{
					isStartupIdentity |= CheckStartupMapping(ProcessorTopology.GetStartupHandoff(index), ApStartup.HandoffSize, virtualPage, physicalPage, present);
					isStartupIdentity |= CheckStartupMapping(ProcessorTopology.GetStartupStack(index), ApStartup.StackSize, virtualPage, physicalPage, present);
				}

				if (isStartupIdentity)
					return;
			}

			if (!localApicMapping.IsNull && !CheckMicrovmDeviceMapping(localApicMapping, virtualPage, physicalPage, present))
				return;
			if (!microvmIoApicMapping.IsNull && !CheckMicrovmDeviceMapping(microvmIoApicMapping, virtualPage, physicalPage, present))
				return;
			if (ioApicMappings != null)
			{
				for (var index = 0; index < ioApicMappings.Length; index++)
					if (!CheckMicrovmDeviceMapping(ioApicMappings[index], virtualPage, physicalPage, present))
						return;
			}

			if ((PageTables.Load32(virtualPage >> 10) & (Constant.Present | Constant.Protected)) == Constant.Protected)
			{
				Debug.WriteLineM1("E", "memory", "x86_page_table.protected_entry_conflict");
				Debug.Fatal();
			}

			PageTables.Store32(virtualPage >> 10, physicalPage | (present ? Constant.Present : 0x0u) | Constant.ReadWrite | Constant.UserSupervisor);
			modified = true;
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			if (modified && (Native.GetCR0() & 0x80000000u) != 0)
				TlbShootdown.Invalidate(present ? TlbShootdownOperation.Other : TlbShootdownOperation.Unmap);
			TlbShootdown.Exit(interruptState);
		}
	}

	private static bool CheckMicrovmDeviceMapping(Pointer mapping, uint virtualPage, uint physicalPage, bool present)
	{
		var page = mapping.ToUInt32();
		if (virtualPage == page && physicalPage == page && present)
			return false;
		if (virtualPage == page || (present && physicalPage == page))
		{
			Debug.WriteLineM1("E", "memory", "x86_page_table.apic_mapping_conflict");
			Debug.Fatal();
		}
		return true;
	}

	private static bool CheckStartupMapping(Pointer start, uint size, uint virtualPage, uint physicalPage, bool present)
	{
		if (start.IsNull)
			return false;

		var address = start.ToUInt32();
		if (StartupMappingVerifier.IsProtectedMappingConflict(address, size, virtualPage, physicalPage, present))
		{
			Debug.WriteLineM1("E", "memory", "x86_page_table.protected_mapping_conflict");
			Debug.Fatal();
		}

		return StartupMappingVerifier.ContainsPage(address, size, virtualPage) && present && virtualPage == physicalPage;
	}

	private static bool CheckTrampolineMapping(Pointer candidate, uint virtualPage, uint physicalPage, bool present)
	{
		var page = candidate.ToUInt32();
		if (TrampolinePageSelector.IsProtectedMappingConflict(page, virtualPage, physicalPage, present))
		{
			Debug.WriteLineM1("E", "memory", "x86_page_table.trampoline_mapping_conflict");
			Debug.Fatal();
		}

		return page != 0 && present && virtualPage == page && physicalPage == page;
	}

	internal static bool TryGetPhysicalAliases(Pointer physicalAddress, ulong[] addresses, out int count)
	{
		count = 0;
		var physical = physicalAddress.ToUInt64();
		if (addresses == null || physical > uint.MaxValue || (physical & (Page.Size - 1)) != 0)
			return false;

		var state = TlbShootdown.Enter();
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
			TlbShootdown.ServicePending();
		try
		{
			if (PageDirectory.IsNull || PageTables.IsNull || (Native.GetCR0() & 0x80000000u) == 0 ||
				(Native.GetCR3() & 0xFFFFF000u) != PageDirectory.ToUInt32())
				return false;

			for (var directoryIndex = 0u; directoryIndex < PageTableCount; directoryIndex++)
			{
				var directory = PageDirectory.Load32(directoryIndex << 2);
				if ((directory & Constant.Present) == 0)
					continue;

				var expected = PageTables.ToUInt32() + directoryIndex * Page.Size;
				if ((directory & (0xFFFFF000u | (1u << 7))) != expected)
				{
					count = 0;
					return false;
				}

				for (var pageIndex = 0u; pageIndex < 1024; pageIndex++)
				{
					var page = (directoryIndex << 10) | pageIndex;
					var entry = PageTables.Load32(page << 2);
					if ((entry & (Constant.Present | Constant.Protected)) == 0 || (entry & 0xFFFFF000u) != physical)
						continue;
					if (count == addresses.Length)
					{
						count = 0;
						return false;
					}

					addresses[count++] = (ulong)page * Page.Size;
				}
			}
			return true;
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			TlbShootdown.Exit(state);
		}
	}

	public static bool SetPageAccessible(Pointer virtualAddress, bool accessible)
	{
		const uint addressMask = 0xFFFFF000u;
		const uint global = 1u << 8;
		var address = virtualAddress.ToUInt32();
		if ((address & (Page.Size - 1)) != 0 || PageDirectory.IsNull || PageTables.IsNull ||
			(Native.GetCR0() & 0x80000000u) == 0 || (Native.GetCR3() & addressMask) != PageDirectory.ToUInt32())
			return false;

		var state = TlbShootdown.Enter();
		var modified = false;
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
			TlbShootdown.ServicePending();
		try
		{
			var directoryIndex = address >> 22;
			var directoryEntry = PageDirectory.Load32(directoryIndex << 2);
			var expectedTable = PageTables.ToUInt32() + directoryIndex * Page.Size;
			if ((directoryEntry & (addressMask | Constant.Present | (1u << 7))) != (expectedTable | Constant.Present))
				return false;
			var offset = address >> 10;
			var entry = PageTables.Load32(offset);
			var physical = entry & addressMask;
			if (physical == 0 || (entry & global) != 0 || IsProtectedDevicePage(address, physical))
				return false;
			if (accessible ? (entry & (Constant.Present | Constant.Protected)) != Constant.Protected :
				(entry & (Constant.Present | Constant.Protected)) != Constant.Present)
				return false;

			PageTables.Store32(offset, accessible ? (entry | Constant.Present) & ~Constant.Protected :
				(entry & ~Constant.Present) | Constant.Protected);
			modified = true;
			return true;
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			if (modified)
				TlbShootdown.Invalidate(TlbShootdownOperation.Protect);
			TlbShootdown.Exit(state);
		}
	}

	public static bool SetGCPollPagePresent(bool present)
	{
		const uint addressMask = 0xFFFFF000u;
		const uint global = 1u << 8;
		const uint largePage = 1u << 7;
		const uint pagingEnabled = 1u << 31;

		if (PageDirectory.IsNull || PageTables.IsNull || (Native.GetCR0() & pagingEnabled) == 0)
			return false;

		var cr3 = Native.GetCR3();
		if ((cr3 & addressMask) != PageDirectory.ToUInt32())
			return false;

		var directoryEntry = PageDirectory.Load32(0);
		if ((directoryEntry & (Constant.Present | largePage)) != Constant.Present || (directoryEntry & addressMask) != PageTables.ToUInt32())
			return false;

		var state = TlbShootdown.Enter();
		var modified = false;
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
			TlbShootdown.ServicePending();
		try
		{
			var offset = GC.GCPollPage.Address >> 10;
			var entry = PageTables.Load32(offset);
			if ((entry & addressMask) != GC.GCPollPage.Address || (entry & global) != 0)
				return false;

			PageTables.Store32(offset, present ? entry | Constant.Present : entry & ~Constant.Present);
			modified = true;
			return true;
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			if (modified)
				TlbShootdown.Invalidate(TlbShootdownOperation.Protect);
			TlbShootdown.Exit(state);
		}
	}

	internal static void PrepareFaultHandler()
	{
		if (!faultScratchPage.IsNull)
		{
			Debug.WriteLineM1("E", "memory", "x86_page_table.fault_handler_already_prepared");
			Debug.Fatal();
		}
		var metadata = PlatformPlug.GetBootReservedRegion();
		if (metadata.Size == 0 || metadata.Size > uint.MaxValue ||
			!IsStartupRangeIdentityMapped(metadata.Address, (uint)metadata.Size) ||
			!IsStartupRangeIdentityMapped(PageDirectory, Page.Size) ||
			!IsStartupRangeIdentityMapped(PageTables, PageTableCount * Page.Size))
		{
			Debug.WriteLineM1("E", "memory", "x86_page_table.fault_metadata_not_identity_mapped");
			Debug.Fatal();
		}

		faultMetadataStart = metadata.Address;
		faultMetadataSize = (uint)metadata.Size;
		faultScratchPage = VirtualPageAllocator.ReservePage();
		if (!StartupMappingVerifier.IsAvailableScratchPage(PageDirectory, PageTables, faultScratchPage.ToUInt32()))
		{
			Debug.WriteLineM1("E", "memory", "x86_page_table.fault_scratch_invalid");
			Debug.Fatal();
		}
		faultMappingsProtected = true;
	}

	internal static void UnmapZeroPage()
	{
		var state = TlbShootdown.Enter();
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
			TlbShootdown.ServicePending();
		try
		{
			// Page 1 remains available for GC polling; AP trampoline and handoff pages stay mapped for startup.
			PageTables.Store32(0, PageTables.Load32(0) & ~Constant.Present);
			zeroPageProtected = true;
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			TlbShootdown.Invalidate();
			TlbShootdown.Exit(state);
		}
	}

	internal static Pointer ResolvePageFault(Pointer virtualAddress)
	{
		const uint addressMask = 0xFFFFF000u;
		var page = virtualAddress.ToUInt32() & addressMask;
		if (page == 0 || page == faultScratchPage.ToUInt32())
			return Pointer.Zero;

		var state = InterruptState.SaveAndDisable();
		while (Interlocked.CompareExchange(ref mappingLock, 1, 0) != 0)
		{
			TlbShootdown.ServicePending();
		}
		try
		{
			var entry = PageTables.Load32(page >> 10);
			if ((entry & (Constant.Present | Constant.Protected)) == Constant.Protected)
				return Pointer.Zero;
			if ((entry & Constant.Present) != 0)
			{
				Native.SetCR3(Native.GetCR3());
				return new Pointer(entry & addressMask);
			}

			if (faultScratchPage.IsNull)
				return Pointer.Zero;

			var physical = PageFrameAllocator.Allocate();
			if (physical.IsNull)
				return Pointer.Zero;

			var scratchOffset = faultScratchPage.ToUInt32() >> 10;
			PageTables.Store32(scratchOffset, physical.ToUInt32() | Constant.Present | Constant.ReadWrite);
			Native.SetCR3(Native.GetCR3());
			Page.ClearPage(faultScratchPage);
			PageTables.Store32(scratchOffset, 0);
			// Publish only after initialization; a second CPU may already be waiting on this fault.
			PageTables.Store32(page >> 10, physical.ToUInt32() | Constant.Present | Constant.ReadWrite | Constant.UserSupervisor);
			Native.SetCR3(Native.GetCR3());
			return physical;
		}
		finally
		{
			Interlocked.Exchange(ref mappingLock, 0);
			InterruptState.Restore(state);
		}
	}

	public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress)
	{
		var address = virtualAddress.ToUInt32();
		var entry = PageTables.Load32((address & 0xFFFFF000u) >> 10);
		return (entry & Constant.Present) == 0 ? Pointer.Zero : new Pointer((entry & 0xFFFFF000u) | (address & 0xFFFu));
	}
}
