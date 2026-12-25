// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.BootMemory;

public static class BootMemoryMap
{
	#region Private Members

	private static BootMemoryList List;

	private static ulong PhysicalMemoryEnd;

	#endregion Private Members

	#region Public API

	public static void Setup()
	{
		var entry = BootPageAllocator.AllocatePage();
		Page.ClearPage(entry);

		List = new BootMemoryList(entry, Page.Size)
		{
			Count = 0
		};
		PhysicalMemoryEnd = 0;
		var platformEntries = Platform.GetImportMemoryMapEntryCount();
		var firmwareMap = HasFirmwareMemoryMap();
		var usePlatformMap = platformEntries != 0;
		var usePlatformFallback = !firmwareMap && !usePlatformMap && Platform.GetAvailableMemoryRange().Size != 0;
		PreflightCapacity(platformEntries, firmwareMap, usePlatformFallback);

		if (firmwareMap)
			ImportFirmwareMemoryMap();
		if (usePlatformMap)
			Platform.ImportMemoryMap();
		ImportPlatformMemoryMap(usePlatformFallback);
	}

	public static BootMemoryMapEntry SetMemoryMap(AddressRange range, BootMemoryType type)
	{
		return SetMemoryMap(range.Address, range.Size, type);
	}

	public static BootMemoryMapEntry SetMemoryMap(Pointer address, ulong size, BootMemoryType type)
	{
		if (size == 0 || address.ToUInt64() > ulong.MaxValue - size || List.Count >= List.Capacity || List.Count >= MaximumEntries)
		{
			Debug.WriteLine("BootMemoryMap: invalid entry or entry capacity exceeded");
			Debug.Fatal();
		}

		var entry = List.GetBootMemoryMapEntry(List.Count);

		entry.StartAddress = address;
		entry.Size = size;
		entry.Type = type;

		List.Count++;

		return entry;
	}

	public static uint MaximumEntries => (Page.Size - sizeof(uint)) / BootMemoryMapEntry.EntrySize;

	public static uint GetBootMemoryMapEntryCount() => List.Count;

	public static uint GetRemainingCapacity() => List.RemainingCapacity;

	public static BootMemoryMapEntry GetBootMemoryMapEntry(uint index)
	{
		return List.GetBootMemoryMapEntry(index);
	}

	public static Pointer GetPhysicalMemoryEnd()
	{
		if (PhysicalMemoryEnd > (Pointer.Size == 4 ? uint.MaxValue : ulong.MaxValue))
			Debug.Fatal();
		return new Pointer(PhysicalMemoryEnd);
	}

	public static ulong GetPhysicalMemoryEndAddress() => PhysicalMemoryEnd;

	public static void SetPhysicalMemoryEnd(Pointer address) => SetPhysicalMemoryEnd(address.ToUInt64());

	public static void SetPhysicalMemoryEnd(ulong address)
	{
		if (address > PhysicalMemoryEnd)
			PhysicalMemoryEnd = address;
	}

	#endregion Public API

	#region Private API

	private static bool HasFirmwareMemoryMap()
	{
		if (Platform.GetImportMemoryMapEntryCount() != 0)
			return false;
		if (Multiboot.Protocol == BootProtocol.Pvh)
			return Multiboot.Pvh.TryGetMemoryMapInfo(out _);
		if (Multiboot.V1.IsAvailable)
			return Multiboot.V1.TryGetMemoryMap(out _, out _);
		return Multiboot.Protocol == BootProtocol.MultibootV2 && Multiboot.V2.MemoryMapEntrySize != 0;
	}

	private static void ImportFirmwareMemoryMap()
	{
		if (Multiboot.Protocol == BootProtocol.Pvh)
			ImportPvhMemoryMap();
		else if (Multiboot.V1.IsAvailable)
			ImportMultibootV1MemoryMap();
		else
			ImportMultibootV2MemoryMap();
	}

	private static void ImportPvhMemoryMap()
	{
		Debug.WriteLine("BootMemoryMap::ImportPvhMemoryMap()");
		if (!Multiboot.Pvh.TryGetMemoryMapInfo(out var memoryMapEntries))
			Debug.Fatal();

		for (var index = 0u; index < memoryMapEntries; index++)
		{
			if (!Multiboot.Pvh.TryGetMemoryMapEntryValidated(index, out var entry))
				Debug.Fatal();
			if (!TryClipToPointerWidth(entry.Address, entry.Size, out var start, out var length) || length == 0)
				continue;
			var type = entry.Type == 1 ? BootMemoryType.Available : BootMemoryType.Reserved;
			SetMemoryMap(new Pointer(start), length, type);
			PhysicalMemoryEnd = BootMemoryMapMath.GetPhysicalMemoryEnd(PhysicalMemoryEnd, start, length, type == BootMemoryType.Available);
		}
	}

	private static void ImportMultibootV1MemoryMap()
	{
		Debug.WriteLine("BootMemoryMap::ImportMultibootV1MemoryMap()");

		if (!Multiboot.V1.TryGetMemoryMap(out _, out var length) || length == 0)
		{
			Debug.WriteLine(" > Valid Multiboot v1 memory map unavailable; refusing to guess available RAM");
			Debug.Fatal();
		}

		var entries = Multiboot.V1.MemoryMapEntries;
		if (entries == 0)
			Debug.Fatal();

		for (var index = 0u; index < entries; index++)
		{
			if (!Multiboot.V1.TryGetMemoryMapEntry(index, out var entry))
				Debug.Fatal();
			if (!TryClipToPointerWidth(entry.BaseAddress, entry.Length, out var start, out var mapLength))
				continue;
			var type = entry.Type == 1 ? BootMemoryType.Available : BootMemoryType.Reserved;
			SetMemoryMap(new Pointer(start), mapLength, type);
			PhysicalMemoryEnd = BootMemoryMapMath.GetPhysicalMemoryEnd(PhysicalMemoryEnd, start, mapLength, type == BootMemoryType.Available);
		}
	}

	private static void ImportMultibootV2MemoryMap()
	{
		Debug.WriteLineM1("D", "memory", "boot_map.multiboot_import.begin");

		var entries = Multiboot.V2.MemoryMapEntries;
		var entry = Multiboot.V2.MemoryMapStart;
		for (var i = 0u; i < entries; i++)
		{
			if (TryClipToPointerWidth(entry.BaseAddress64, entry.Length, out var start, out var length))
			{
				var type = entry.Type == 1 ? BootMemoryType.Available : BootMemoryType.Reserved;
				SetMemoryMap(new Pointer(start), length, type);
				PhysicalMemoryEnd = BootMemoryMapMath.GetPhysicalMemoryEnd(PhysicalMemoryEnd, start, length, type == BootMemoryType.Available);
			}
			entry = entry.GetNext();
		}
	}

	private static bool TryClipToPointerWidth(ulong start, ulong length, out ulong clippedStart, out ulong clippedLength)
		=> BootMemoryMapMath.TryClipRange(start, length, Pointer.Size, 0, out clippedStart, out clippedLength);

	private static void PreflightCapacity(uint platformEntries, bool firmwareMap, bool usePlatformFallback)
	{
		var firmwareEntries = !firmwareMap ? 0u : Multiboot.Protocol == BootProtocol.Pvh ? CountImportablePvhEntries() :
			Multiboot.V1.IsAvailable ? CountImportableV1Entries() : CountImportableV2Entries();
		const uint requiredPlatformEntries = 2;
		var optionalFramebufferEntries = (Platform.GetBootFramebufferWorkspaceRange().Size != 0 ? 1u : 0u) +
			(Platform.GetBootFramebufferRange().Size != 0 ? 1u : 0u);
		if (!BootMemoryMapMath.TryGetImportCapacity(platformEntries, firmwareEntries, usePlatformFallback,
			requiredPlatformEntries + optionalFramebufferEntries, List.Capacity, out _))
			Debug.Fatal();
	}

	private static uint CountImportablePvhEntries()
	{
		if (!Multiboot.Pvh.TryGetMemoryMapInfo(out var memoryMapEntries))
			Debug.Fatal();
		var required = 0u;
		for (var index = 0u; index < memoryMapEntries; index++)
		{
			if (!Multiboot.Pvh.TryGetMemoryMapEntryValidated(index, out var entry))
				Debug.Fatal();
			if (TryClipToPointerWidth(entry.Address, entry.Size, out _, out var length) && length != 0)
				required++;
		}
		return required;
	}

	private static uint CountImportableV1Entries()
	{
		if (!Multiboot.V1.TryGetMemoryMap(out _, out var length) || length == 0)
		{
			Debug.WriteLine(" > Valid Multiboot v1 memory map unavailable; refusing to guess available RAM");
			Debug.Fatal();
		}
		var entries = Multiboot.V1.MemoryMapEntries;
		if (entries == 0)
			Debug.Fatal();
		var required = 0u;
		for (var index = 0u; index < entries; index++)
		{
			if (!Multiboot.V1.TryGetMemoryMapEntry(index, out var entry))
				Debug.Fatal();
			if (TryClipToPointerWidth(entry.BaseAddress, entry.Length, out _, out _))
				required = checked(required + 1);
		}
		return required;
	}

	private static uint CountImportableV2Entries()
	{
		var required = 0u;
		var entries = Multiboot.V2.MemoryMapEntries;
		var entry = Multiboot.V2.MemoryMapStart;
		for (var index = 0u; index < entries; index++)
		{
			if (TryClipToPointerWidth(entry.BaseAddress64, entry.Length, out _, out _))
				required = checked(required + 1);
			entry = entry.GetNext();
		}
		return required;
	}

	private static void ImportPlatformMemoryMap(bool usePlatformFallback)
	{
		if (usePlatformFallback)
		{
			var availableMemoryRange = Platform.GetAvailableMemoryRange();
			if (!TryClipToPointerWidth(availableMemoryRange.Address.ToUInt64(), availableMemoryRange.Size, out var start, out var length))
				Debug.Fatal();
			SetMemoryMap(new Pointer(start), length, BootMemoryType.Available);
			SetPhysicalMemoryEnd(start + length);
		}

		SetRequiredMemoryMap(Platform.GetBootReservedRegion(), BootMemoryType.Kernel);
		SetRequiredMemoryMap(Platform.GetInitialGCMemoryPool(), BootMemoryType.Kernel);

		var framebufferWorkspace = Platform.GetBootFramebufferWorkspaceRange();
		if (framebufferWorkspace.Size != 0)
			SetMemoryMap(framebufferWorkspace, BootMemoryType.Kernel);

		var framebufferRange = Platform.GetBootFramebufferRange();
		if (framebufferRange.Size != 0)
			SetMemoryMap(framebufferRange, BootMemoryType.Reserved);
	}

	private static void SetRequiredMemoryMap(AddressRange range, BootMemoryType type)
	{
		if (range.Size == 0)
			Debug.Fatal();
		SetMemoryMap(range, type);
	}

	#endregion Private API

	#region Diagnostic

	public static void Dump()
	{
		Debug.WriteLineM1("D", "memory", "boot_map.dump.begin", "entries", List.Count);

		for (var slot = 0u; slot < List.Count; slot++)
		{
			var entry = GetBootMemoryMapEntry(slot);

			Debug.WriteLineM1("D", "memory", "boot_map.entry.start", "slot", slot, "address", entry.StartAddress.ToUInt64());
			Debug.WriteLineM1("D", "memory", "boot_map.entry.size", "slot", slot, "bytes", entry.Size);
			Debug.WriteLineM1("D", "memory", "boot_map.entry.type", "slot", slot, "type", (ulong)(byte)entry.Type);
		}

		Debug.WriteLineM1("D", "memory", "boot_map.dump.complete");

		#endregion Diagnostic
	}
}
