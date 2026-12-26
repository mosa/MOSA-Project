// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.BootMemory;

public static class BootMemoryMap
{
	#region Private Members

	private static BootMemoryList List;

	private static Pointer PhysicalMemoryEnd;

	#endregion Private Members

	#region Public API

	public static void Setup()
	{
		var entry = BootPageAllocator.AllocatePage();
		Page.ClearPage(entry);

		List = new BootMemoryList(entry)
		{
			Count = 0
		};

		ImportMultibootV2MemoryMap();
		Platform.ImportMemoryMap();
		ImportPlatformMemoryMap();
	}

	public static BootMemoryMapEntry SetMemoryMap(AddressRange range, BootMemoryType type)
	{
		return SetMemoryMap(range.Address, range.Size, type);
	}

	public static BootMemoryMapEntry SetMemoryMap(Pointer address, ulong size, BootMemoryType type)
	{
		if (List.Count >= MaximumEntries)
		{
			Debug.WriteLine("BootMemoryMap: entry capacity exceeded");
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

	public static BootMemoryMapEntry GetBootMemoryMapEntry(uint index)
	{
		return List.GetBootMemoryMapEntry(index);
	}

	public static Pointer GetPhysicalMemoryEnd()
	{
		return PhysicalMemoryEnd;
	}

	public static ulong GetPhysicalMemoryEndAddress() => PhysicalMemoryEnd.ToUInt64();

	public static void SetPhysicalMemoryEnd(Pointer address)
	{
		if (address > PhysicalMemoryEnd)
			PhysicalMemoryEnd = address;
	}

	#endregion Public API

	#region Private API

	private static void ImportMultibootV2MemoryMap()
	{
		Debug.WriteLineM1("D", "memory", "boot_map.multiboot_import.begin");

		if (!Multiboot.IsAvailable || Multiboot.V2.MemoryMapEntrySize == 0)
			return;

		PhysicalMemoryEnd = new Pointer((long)((ulong)Multiboot.V2.MemoryUpper * 1024 + 0x100000));

		Debug.WriteLineM1("I", "memory", "boot_map.physical_end", "address", PhysicalMemoryEnd.ToUInt64());

		var entry = Multiboot.V2.MemoryMapStart;
		for (var i = 0; i < Multiboot.V2.MemoryMapEntries; i++)
		{
			var start = entry.BaseAddress64;
			var length = entry.Length;
			if (Pointer.Size == 4)
			{
				var limit = PhysicalMemoryEnd.ToUInt64();
				if (start >= limit)
				{
					entry = entry.GetNext();
					continue;
				}
				if (length > limit - start)
					length = limit - start;
			}

			SetMemoryMap(new Pointer(start), length, entry.Type == 1 ? BootMemoryType.Available : BootMemoryType.Reserved);
			entry = entry.GetNext();
		}
	}

	private static void ImportPlatformMemoryMap()
	{
		var availableMemoryRange = Platform.GetAvailableMemoryRange();
		if (PhysicalMemoryEnd.IsNull && availableMemoryRange.Size != 0)
		{
			PhysicalMemoryEnd = availableMemoryRange.Address + availableMemoryRange.Size;
			SetMemoryMap(availableMemoryRange, BootMemoryType.Available);
		}

		SetMemoryMap(Platform.GetBootReservedRegion(), BootMemoryType.Kernel);
		SetMemoryMap(Platform.GetInitialGCMemoryPool(), BootMemoryType.Kernel);

		var framebufferWorkspace = Platform.GetBootFramebufferWorkspaceRange();
		if (framebufferWorkspace.Size != 0)
			SetMemoryMap(framebufferWorkspace, BootMemoryType.Kernel);

		var framebufferRange = Platform.GetBootFramebufferRange();
		if (framebufferRange.Size != 0)
			SetMemoryMap(framebufferRange, BootMemoryType.Reserved);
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
