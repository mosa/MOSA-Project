// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// Firmware processor entries retained outside the managed heap for early x86 startup.
/// </summary>
internal static class ProcessorTopology
{
	private const uint EntrySize = 8;
	private const uint TrampolinePageSize = 4096;
	private const uint TrampolineSearchStart = 0x10000;
	private const uint TrampolineSearchEnd = 0xA0000;
	private static Pointer entries;
	private static Pointer bootstrapStackFrame;

	public static int Count { get; private set; }

	public static ulong LocalApicAddress { get; private set; }

	public static Pointer TrampolinePage { get; private set; }

	public static bool TrampolinePageMappingVerified { get; private set; }

	public static bool HasBootstrapApicId { get; private set; }

	public static uint BootstrapApicId { get; private set; }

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
		LocalApicAddress = inventory.LocalApicAddress;
		entries = Count == 0 ? Pointer.Zero : InitialGCMemory.AllocateMemory((uint)Count * EntrySize);

		for (var index = 0; index < Count; index++)
		{
			var processor = inventory.Processors[index];
			var entry = entries + (uint)index * EntrySize;
			entry.Store32(0, processor.ApicId);
			entry.Store32(4, (processor.Enabled ? 1u : 0u) | (processor.OnlineCapable ? 2u : 0u) | (processor.IsX2Apic ? 4u : 0u));
		}

		HasBootstrapApicId = false;
		TrampolinePage = Pointer.Zero;
		TrampolinePageMappingVerified = false;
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
			Debug.WriteLine("ACPI: verified low-memory trampoline candidate: ", new Hex(trampolinePage));
		}
		else
		{
			Debug.WriteLine("ACPI: no verified low-memory trampoline candidate; AP startup unavailable");
		}
	}

	public static uint GetApicId(int index) => GetEntry(index).Load32();

	public static bool IsX2Apic(int index) => (GetEntry(index).Load32(4) & 4) != 0;

	public static bool IsEnabled(int index) => (GetEntry(index).Load32(4) & 1) != 0;

	public static bool IsOnlineCapable(int index) => (GetEntry(index).Load32(4) & 2) != 0;

	private static Pointer GetEntry(int index)
	{
		if (index < 0 || index >= Count)
			Debug.Fatal();

		return entries + (uint)index * EntrySize;
	}

	private static bool TryFindTrampolinePage(out Pointer page)
	{
		page = Pointer.Zero;
		if (bootstrapStackFrame.IsNull || !Multiboot.V2.TryGetTag(6, out var map, out var mapSize) || mapSize < 8)
			return false;

		var entrySize = map.Load32();
		if (entrySize < 24 || map.Load32(4) != 0 || (mapSize - 8) % entrySize != 0)
			return false;

		var searchEnd = new Pointer(0x413).Load16() * 1024u;
		if (searchEnd < TrampolineSearchStart + TrampolinePageSize)
			return false;
		if (searchEnd > TrampolineSearchEnd)
			searchEnd = TrampolineSearchEnd;

		var ebdaSegment = new Pointer(0x40E).Load16();
		if (ebdaSegment != 0)
		{
			var ebdaStart = (uint)ebdaSegment << 4;
			if (ebdaStart < TrampolineSearchStart || ebdaStart > TrampolineSearchEnd)
				return false;
			if (ebdaStart < searchEnd)
				searchEnd = ebdaStart;
		}

		searchEnd &= ~(TrampolinePageSize - 1);
		var minimumAddress = ((bootstrapStackFrame.ToUInt64() / TrampolinePageSize) + 1) * TrampolinePageSize;
		for (var end = searchEnd; end >= TrampolineSearchStart + TrampolinePageSize; end -= TrampolinePageSize)
		{
			var start = end - TrampolinePageSize;
			if (start < minimumAddress)
				break;
			if (!IsUnambiguouslyAvailable(map, mapSize, entrySize, start, end))
				continue;

			var candidate = new Pointer(start);
			if (!Multiboot.V2.IsRangeAvailableToKernel(candidate, TrampolinePageSize))
				continue;

			page = candidate;
			return true;
		}

		return false;
	}

	private static bool IsUnambiguouslyAvailable(Pointer map, uint mapSize, uint entrySize, uint start, uint end)
	{
		var hasContainingAvailableEntry = false;
		for (var offset = 8u; offset < mapSize; offset += entrySize)
		{
			var entry = map + offset;
			var entryStart = entry.Load64();
			var entryLength = entry.Load64(8);
			if (entryLength == 0 || entryLength > ulong.MaxValue - entryStart)
				return false;

			var entryEnd = entryStart + entryLength;
			if ((ulong)start >= entryEnd || entryStart >= end)
				continue;

			if (entry.Load32(16) != 1 || entryStart > start || entryEnd < end || hasContainingAvailableEntry)
				return false;

			hasContainingAvailableEntry = true;
		}

		return hasContainingAvailableEntry;
	}

	private static bool TryGetBootstrapApicId(out uint id)
	{
		id = 0;
		if (!LocalAPIC.CheckAPIC() || !MSR.HasMSR())
		{
			Debug.WriteLine("ACPI: xAPIC or MSR support unavailable");
			return false;
		}

		var apicBase = MSR.GetMSR(LocalAPIC.IA32_APIC_BASE_MSR);
		Debug.WriteLine("ACPI: IA32_APIC_BASE: ", new Hex(apicBase));
		if ((apicBase & LocalAPIC.IA32_APIC_BASE_MSR_ENABLE) == 0 ||
			(apicBase & LocalAPIC.IA32_APIC_BASE_MSR_X2APIC) != 0 ||
			(apicBase >> 32) != 0)
		{
			Debug.WriteLine("ACPI: enabled 32-bit xAPIC MMIO unavailable");
			return false;
		}

		var address = apicBase & 0xFFFFF000UL;
		if (address == 0 || address != LocalApicAddress)
		{
			Debug.WriteLine("ACPI: MADT local APIC address differs from IA32_APIC_BASE");
			return false;
		}

		id = new Pointer(address).Load32(0x20) >> 24;
		return true;
	}
}
