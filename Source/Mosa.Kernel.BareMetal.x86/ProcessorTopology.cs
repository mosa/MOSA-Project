// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// Firmware processor entries retained outside the managed heap for early x86 startup.
/// </summary>
internal static class ProcessorTopology
{
	internal const uint UnknownTopologyId = uint.MaxValue;
	internal const byte UnknownCoreType = byte.MaxValue;
	private const uint EntrySize = 52;
	private static Pointer entries;
	private static Pointer bootstrapStackFrame;
	private static Pointer schedulerSlotsByApicId;
	private static Pointer schedulerApicMapping;

	public static int Count { [NoSafePoint] get; private set; }

	public static int OnlineProcessorCount { [NoSafePoint] get; private set; } = 1;

	internal static void SetOnlineProcessorCount(int count)
	{
		OnlineProcessorCount = count > 0 ? count : 1;
	}

	internal static void InitializeSchedulerLookup()
	{
		if (!HasBootstrapApicId || !PageTable.TryGetVerifiedLocalApicMapping(out var mapping))
		{
			if (OnlineProcessorCount != 1)
				Debug.Fatal();
			return;
		}

		var slots = InitialGCMemory.AllocateMemory(256 * 4);
		for (var id = 0u; id < 256; id++)
			slots.Store32(id * 4, uint.MaxValue);

		for (var index = 0; index < Count; index++)
		{
			var id = GetApicId(index);
			var slot = id == BootstrapApicId ? 0 : GetSchedulerSlot(index);

			if (!IsEnabled(index) || id >= 256 || (id != BootstrapApicId && (IsX2Apic(index) || slot == 0)))
				continue;

			if (slot >= OnlineProcessorCount || slots.Load32(id * 4) != uint.MaxValue)
				Debug.Fatal();

			slots.Store32(id * 4, (uint)slot);
		}

		if (BootstrapApicId >= 256 || slots.Load32(BootstrapApicId * 4) != 0)
			Debug.Fatal();

		schedulerSlotsByApicId = slots;
		schedulerApicMapping = mapping;
	}

	[NoSafePoint]
	internal static int GetCurrentSchedulerSlot()
	{
		if (schedulerApicMapping.IsNull)
			return 0;

		var apicId = schedulerApicMapping.Load32(0x20) >> 24;
		return (int)schedulerSlotsByApicId.Load32(apicId * 4);
	}

	public static ulong LocalApicAddress { get; private set; }

	public static Pointer TrampolinePage { get; private set; }

	public static bool TrampolinePageMappingVerified { get; private set; }

	public static bool TrampolinePageOwnershipVerified { get; private set; }

	public static bool HasBootstrapApicId { [NoSafePoint] get; private set; }

	public static uint BootstrapApicId { [NoSafePoint] get; private set; }

	internal static void SetBootstrapStackFrame(Pointer stackFrame)
	{
		bootstrapStackFrame = stackFrame;
	}

	internal static void SetTrampolinePageMappingVerified(bool verified)
	{
		TrampolinePageMappingVerified = verified && !TrampolinePage.IsNull;
	}

	public static void Initialize(MADTProcessorInventory inventory)
	{
		Count = inventory.Processors.Length;
		OnlineProcessorCount = 1;
		LocalApicAddress = inventory.LocalApicAddress;
		entries = Count == 0 ? Pointer.Zero : InitialGCMemory.AllocateMemory((uint)Count * EntrySize);

		for (var index = 0; index < Count; index++)
		{
			var processor = inventory.Processors[index];
			var entry = entries + (uint)index * EntrySize;
			entry.Store32(0, processor.ApicId);
			entry.Store32(4, (processor.Enabled ? 1u : 0u) | (processor.OnlineCapable ? 2u : 0u) | (processor.IsX2Apic ? 4u : 0u));
			entry.Store32(20, 0);
			entry.Store32(24, UnknownTopologyId);
			entry.Store32(28, UnknownTopologyId);
			entry.Store32(32, UnknownTopologyId);
			entry.Store8(36, UnknownCoreType);
			entry.Store32(40, UnknownTopologyId);
			entry.Store32(44, UnknownTopologyId);
			entry.Store32(48, UnknownTopologyId);
		}

		HasBootstrapApicId = false;
		TrampolinePage = Pointer.Zero;
		TrampolinePageMappingVerified = false;
		TrampolinePageOwnershipVerified = false;
		if (TryGetBootstrapApicId(out var bootstrapId))
		{
			for (var index = 0; index < Count; index++)
			{
				if (IsEnabled(index) && GetApicId(index) == bootstrapId)
				{
					BootstrapApicId = bootstrapId;
					HasBootstrapApicId = true;
					break;
				}
			}
		}

		if (HasBootstrapApicId && TryFindTrampolinePage(out var trampolinePage))
		{
			TrampolinePage = trampolinePage;
			TrampolinePageOwnershipVerified = Multiboot.V2.IsLimineBootloader();
			if (TrampolinePageOwnershipVerified)
				Debug.WriteLineM1("I", "smp", "x86_trampoline.ownership_verified", "address", trampolinePage);
			else
				Debug.WriteLineM1("W", "smp", "x86_trampoline.ownership_unsupported");
		}
		else
		{
			Debug.WriteLineM1("W", "smp", "x86_trampoline.candidate_unavailable");
		}
	}

	[NoSafePoint]
	public static uint GetApicId(int index) => GetEntry(index).Load32();

	[NoSafePoint]
	public static bool IsX2Apic(int index) => (GetEntry(index).Load32(4) & 4) != 0;

	[NoSafePoint]
	public static bool IsEnabled(int index) => (GetEntry(index).Load32(4) & 1) != 0;

	public static bool IsOnlineCapable(int index) => (GetEntry(index).Load32(4) & 2) != 0;

	internal static Pointer GetTrampolineCandidate(int index) => new Pointer(GetEntry(index).Load32(8));

	internal static Pointer GetStartupHandoff(int index) => new Pointer(GetEntry(index).Load32(12));

	internal static Pointer GetStartupStack(int index) => new Pointer(GetEntry(index).Load32(16));

	[NoSafePoint]
	internal static int GetSchedulerSlot(int index) => (int)GetEntry(index).Load32(20);

	internal static void SetSchedulerSlot(int index, int slot) => GetEntry(index).Store32(20, (uint)slot);

	internal static uint GetPackageId(int index) => GetEntry(index).Load32(24);

	internal static uint GetCoreId(int index) => GetEntry(index).Load32(28);

	internal static uint GetSiblingIndex(int index) => GetEntry(index).Load32(32);

	internal static byte GetCoreType(int index) => GetEntry(index).Load8(36);

	[NoSafePoint]
	internal static void SetCurrentTopology(uint apicId, uint package, uint core, uint group, uint sibling, uint rank, uint shifts)
	{
		for (var index = 0; index < Count; index++)
		{
			if (GetApicId(index) != apicId || !IsEnabled(index))
				continue;

			var entry = GetEntry(index);
			entry.Store32(24, package);
			entry.Store32(28, core);
			entry.Store32(32, sibling);
			entry.Store32(40, group);
			entry.Store32(44, rank);
			entry.Store32(48, shifts);
			return;
		}
	}

	internal static void PublishSchedulerTopology()
	{
		ProcessorInformation.InitializeTopology(OnlineProcessorCount);
		if (!HasBootstrapApicId)
			return;

		var shifts = UnknownTopologyId;
		var inconsistent = false;
		for (var index = 0; index < Count; index++)
		{
			var id = GetApicId(index);
			if (!IsEnabled(index) || (id != BootstrapApicId && GetSchedulerSlot(index) == 0))
				continue;

			var current = GetEntry(index).Load32(48);
			if (current == UnknownTopologyId)
				continue;
			if (shifts != UnknownTopologyId && shifts != current)
				inconsistent = true;
			shifts = current;
		}

		for (var index = 0; index < Count; index++)
		{
			var id = GetApicId(index);
			var slot = id == BootstrapApicId ? 0 : GetSchedulerSlot(index);
			if (!IsEnabled(index) || (id != BootstrapApicId && slot == 0))
				continue;

			var entry = GetEntry(index);
			var info = inconsistent || entry.Load32(24) == UnknownTopologyId
				? ProcessorTopologyInfo.CreateUnknown(slot, id)
				: new ProcessorTopologyInfo(slot, id, entry.Load32(24), entry.Load32(28), entry.Load32(40),
					entry.Load32(32), entry.Load32(44), UnknownCoreType, ProcessorTopologyInfo.UnknownCacheSize,
					ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize);
			ProcessorInformation.SetTopology(info);
		}
	}

	internal static void SetStartupResources(int index, Pointer handoff, Pointer stack)
	{
		var entry = GetEntry(index);
		if (handoff.IsNull || stack.IsNull || entry.Load32(12) != 0 || entry.Load32(16) != 0)
			Debug.Fatal();
		entry.Store32(12, handoff.ToUInt32());
		entry.Store32(16, stack.ToUInt32());
	}

	internal static void ReserveTrampolineCandidates()
	{
		if (TrampolinePage.IsNull)
			return;

		if (!TrampolinePageSelector.HasReservationCapacity(BootMemory.BootMemoryMap.GetBootMemoryMapEntryCount(), BootMemory.BootMemoryMapEntry.EntrySize))
		{
			Debug.WriteLineM1("E", "smp", "x86_trampoline.map_capacity_exceeded");
			TrampolinePage = Pointer.Zero;
			return;
		}

		BootMemory.BootMemoryMap.SetMemoryMap(TrampolinePage, Page.Size, BootMemory.BootMemoryType.Kernel);
		Debug.WriteLineM1("I", "smp", "x86_trampoline.candidate_reserved", "address", TrampolinePage);

		if (!BootSettings.EnableSecondaryProcessors)
			return;

		var nextPage = TrampolinePage;
		var assigned = 0;
		for (var index = 0; index < Count; index++)
		{
			if (!IsEnabled(index) || IsX2Apic(index) || GetApicId(index) == BootstrapApicId)
				continue;

			if (assigned != 0)
			{
				if (!TrampolinePageSelector.HasReservationCapacity(BootMemory.BootMemoryMap.GetBootMemoryMapEntryCount(), BootMemory.BootMemoryMapEntry.EntrySize) ||
					!TrampolinePageSelector.TryFindBelow(Multiboot.V2, bootstrapStackFrame,
						new Pointer(0x413).Load16(), new Pointer(0x40E).Load16(), nextPage.ToUInt32(), out nextPage))
				{
					Debug.WriteLineM1("W", "smp", "x86_trampoline.additional_candidate_unavailable");
					break;
				}

				BootMemory.BootMemoryMap.SetMemoryMap(nextPage, Page.Size, BootMemory.BootMemoryType.Kernel);
				Debug.WriteLineM1("I", "smp", "x86_trampoline.candidate_reserved", "address", nextPage);
			}

			GetEntry(index).Store32(8, nextPage.ToUInt32());
			assigned++;
			Debug.WriteLineM1("D", "smp", "x86_trampoline.candidate_assigned", "apic_id", (ulong)GetApicId(index), "address", nextPage);
		}
	}

	[NoSafePoint]
	private static Pointer GetEntry(int index)
	{
		if (index < 0 || index >= Count)
			Debug.Fatal();

		return entries + (uint)index * EntrySize;
	}

	private static bool TryFindTrampolinePage(out Pointer page)
	{
		return TrampolinePageSelector.TryFind(Multiboot.V2, bootstrapStackFrame,
			new Pointer(0x413).Load16(), new Pointer(0x40E).Load16(), out page);
	}

	private static bool TryGetBootstrapApicId(out uint id)
	{
		id = 0;
		if (!LocalAPIC.CheckAPIC() || !MSR.HasMSR())
		{
			Debug.WriteLineM1("W", "smp", "x86_acpi.apic_or_msr_unavailable");
			return false;
		}

		var apicBase = MSR.GetMSR(LocalAPIC.IA32_APIC_BASE_MSR);
		Debug.WriteLineM1("D", "smp", "x86_acpi.apic_base", "value", apicBase);
		if ((apicBase & LocalAPIC.IA32_APIC_BASE_MSR_ENABLE) == 0 ||
			(apicBase & LocalAPIC.IA32_APIC_BASE_MSR_X2APIC) != 0 ||
			(apicBase >> 32) != 0)
		{
			Debug.WriteLineM1("W", "smp", "x86_acpi.apic_mmio_unavailable");
			return false;
		}

		var address = apicBase & 0xFFFFF000UL;
		if (address == 0 || address != LocalApicAddress)
		{
			Debug.WriteLineM1("E", "smp", "x86_acpi.apic_address_mismatch");
			return false;
		}

		id = new Pointer(address).Load32(0x20) >> 24;
		return true;
	}
}
