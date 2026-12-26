// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Provides bounded access to the version 1 Xen PVH hvm_start_info structure.
/// </summary>
public readonly struct PvhStartInfo
{
	public const uint Magic = 0x336EC578;
	public const uint SupportedVersion = 1;
	public const uint StructureSize = 56;
	public const uint MemoryMapEntrySize = 24;
	public const uint ModuleEntrySize = 32;

	private const uint MaximumModules = 1024;
	private const uint MaximumMemoryMapEntries = 65536;
	private const uint MaximumCommandLineLength = 65536;
	private const uint MaximumRsdpSize = 4096;

	private readonly Pointer pointer;

	public bool IsAvailable => BootPhysicalRange.IsValid(pointer.ToUInt64(), StructureSize) &&
		pointer.Load32() == Magic && pointer.Load32(4) == SupportedVersion && pointer.Load32(52) == 0 && HasValidPointers;

	public uint Version => IsAvailable ? GetRawUInt32(4) : 0;

	public uint Flags => IsAvailable ? GetRawUInt32(8) : 0;

	public uint ModuleCount => IsAvailable ? GetRawUInt32(12) : 0;

	public Pointer ModuleList => GetOptionalPointer(16);

	public Pointer CommandLine => GetOptionalPointer(24);

	public Pointer Rsdp => GetOptionalPointer(32);

	public Pointer MemoryMap => GetOptionalPointer(40);

	public uint MemoryMapEntries => IsAvailable ? GetRawUInt32(48) : 0;

	private uint RawModuleCount => GetRawUInt32(12);

	private uint RawMemoryMapEntries => GetRawUInt32(48);

	private bool HasValidPointers
	{
		get
		{
			if (!BootPhysicalRange.IsValid(pointer.ToUInt64(), StructureSize) || RawModuleCount > MaximumModules || RawMemoryMapEntries > MaximumMemoryMapEntries)
				return false;
			if (!IsOptionalPointerValid(16, (ulong)RawModuleCount * ModuleEntrySize) ||
				!IsOptionalPointerValid(40, (ulong)RawMemoryMapEntries * MemoryMapEntrySize) ||
				!IsOptionalPointerValid(24, 0) || !IsOptionalPointerValid(32, 0))
				return false;

			var memoryMap = pointer.Load64(40);
			if (RawMemoryMapEntries != 0 && !IsPhysicalRangeValid(memoryMap, (ulong)RawMemoryMapEntries * MemoryMapEntrySize))
				return false;

			var modules = pointer.Load64(16);
			if (RawModuleCount != 0 && !IsPhysicalRangeValid(modules, (ulong)RawModuleCount * ModuleEntrySize))
				return false;

			return IsStringValid(pointer.Load64(24)) && IsRsdpValid(pointer.Load64(32)) && AreModulesValid(modules);
		}
	}

	public PvhStartInfo(Pointer pointer)
	{
		this.pointer = pointer;
	}

	public bool TryGetMemoryMapEntry(uint index, out PvhMemoryMapEntry entry)
	{
		entry = default;
		if (!IsAvailable)
			return false;

		return TryGetMemoryMapEntryValidated(index, out entry);
	}

	// The caller must validate IsAvailable before using this allocation-free
	// path. Map imports use it to avoid revalidating the complete structure for
	// every entry.
	internal bool TryGetMemoryMapEntryValidated(uint index, out PvhMemoryMapEntry entry)
	{
		entry = default;
		if (index >= RawMemoryMapEntries || RawMemoryMapEntries > MaximumMemoryMapEntries)
			return false;

		var map = GetRawPointer(40);
		if (map.IsNull || !IsPhysicalRangeValid(map.ToUInt64(), (ulong)RawMemoryMapEntries * MemoryMapEntrySize))
			return false;

		entry = new PvhMemoryMapEntry(map + index * MemoryMapEntrySize);
		return entry.IsEmpty || entry.IsValid;
	}

	internal bool TryGetMemoryMapInfo(out uint count)
	{
		count = 0;
		if (!IsAvailable)
			return false;

		count = RawMemoryMapEntries;
		return count != 0;
	}

	public bool TryGetModule(uint index, out PvhModuleEntry module)
	{
		module = default;
		if (!IsAvailable || index >= RawModuleCount || RawModuleCount > MaximumModules)
			return false;

		var modules = GetRawPointer(16);
		if (modules.IsNull || !IsPhysicalRangeValid(modules.ToUInt64(), (ulong)RawModuleCount * ModuleEntrySize))
			return false;

		module = new PvhModuleEntry(modules + index * ModuleEntrySize);
		return module.IsValid;
	}

	public bool IsRangeAvailableToKernel(Pointer address, ulong size)
	{
		if (!IsAvailable || !BootPhysicalRange.IsValid(address.ToUInt64(), size))
			return false;

		var start = address.ToUInt64();
		var end = start + size;

		if (OverlapsBootOwnedRangesValidated(start, end))
			return false;

		var found = false;
		for (var index = 0u; index < RawMemoryMapEntries; index++)
		{
			if (!TryGetMemoryMapEntryValidated(index, out var entry))
				return false;
			if (entry.IsEmpty)
				continue;
			if (start >= entry.Address && start - entry.Address <= entry.Size && size <= entry.Size - (start - entry.Address))
			{
				if (entry.Type != 1)
					return false;
				found = true;
			}
			else if (start < entry.Address + entry.Size && entry.Address < end)
				return false;
		}

		return found;
	}

	public bool OverlapsBootOwnedRanges(ulong start, ulong end)
	{
		if (!IsAvailable || end < start)
			return true;

		return OverlapsBootOwnedRangesValidated(start, end);
	}

	private bool OverlapsBootOwnedRangesValidated(ulong start, ulong end)
	{
		if (RangesOverlap(start, end, pointer.ToUInt64(), pointer.ToUInt64() + StructureSize))
			return true;
		if (OverlapsPhysicalRange(start, end, GetRawPointer(40), (ulong)RawMemoryMapEntries * MemoryMapEntrySize) ||
			OverlapsPhysicalRange(start, end, GetRawPointer(16), (ulong)RawModuleCount * ModuleEntrySize))
			return true;

		var rsdp = pointer.Load64(32);
		if (rsdp != 0 && RangesOverlap(start, end, rsdp, rsdp + GetRsdpLength(rsdp)))
			return true;
		if (OverlapsString(start, end, pointer.Load64(24)))
			return true;

		var modules = pointer.Load64(16);
		for (var index = 0u; index < RawModuleCount; index++)
		{
			var module = new PvhModuleEntry(new Pointer(modules + index * ModuleEntrySize));
			if (RangesOverlap(start, end, module.Address, module.Address + module.Size) ||
				OverlapsString(start, end, module.CommandLineAddress))
				return true;
		}

		return false;
	}

	private bool OverlapsPhysicalRange(ulong start, ulong end, Pointer address, ulong size)
		=> address.IsNull || size == 0 ? false : RangesOverlap(start, end, address.ToUInt64(), address.ToUInt64() + size);

	private bool OverlapsString(ulong start, ulong end, ulong address)
	{
		if (address == 0)
			return false;
		var length = GetStringLength(address);
		return length == 0 || RangesOverlap(start, end, address, address + length);
	}

	private bool AreModulesValid(ulong modules)
	{
		for (var index = 0u; index < RawModuleCount; index++)
		{
			var module = new PvhModuleEntry(new Pointer(modules + index * ModuleEntrySize));
			if (!module.IsValid || !IsStringValid(module.CommandLineAddress))
				return false;
		}
		return true;
	}

	private bool IsOptionalPointerValid(int offset, ulong requiredSize)
	{
		var address = pointer.Load64(offset);
		if (address == 0)
			return requiredSize == 0;
		return requiredSize == 0 ? IsPhysicalRangeValid(address, 1) : IsPhysicalRangeValid(address, requiredSize);
	}

	private Pointer GetOptionalPointer(int offset)
	{
		if (!IsAvailable)
			return Pointer.Zero;
		return GetRawPointer(offset);
	}

	private Pointer GetRawPointer(int offset)
	{
		var address = pointer.Load64(offset);
		return address == 0 ? Pointer.Zero : new Pointer(address);
	}

	private uint GetRawUInt32(int offset) => pointer.Load32(offset);

	private static bool IsStringValid(ulong address)
	{
		return address == 0 || IsPhysicalRangeValid(address, 1) && GetStringLength(address) != 0;
	}

	private static uint GetStringLength(ulong address)
	{
		for (var index = 0u; index < MaximumCommandLineLength; index++)
		{
			if (!IsPhysicalRangeValid(address + index, 1))
				return 0;
			if (new Pointer(address + index).Load8() == 0)
				return index + 1;
		}
		return 0;
	}

	private static bool IsRsdpValid(ulong address)
	{
		if (address == 0)
			return true;
		if (!IsPhysicalRangeValid(address, 20))
			return false;
		var rsdp = new Pointer(address);
		if (rsdp.Load32() != 0x20445352 || rsdp.Load32(4) != 0x20525450 || !ChecksumValid(rsdp, 20))
			return false;
		if (rsdp.Load8(15) < 2)
			return true;
		if (!IsPhysicalRangeValid(address, 36))
			return false;

		var length = rsdp.Load32(20);
		return length >= 36 && length <= MaximumRsdpSize && IsPhysicalRangeValid(address, length) && ChecksumValid(rsdp, length);
	}

	private static uint GetRsdpLength(ulong address)
	{
		var rsdp = new Pointer(address);
		return rsdp.Load8(15) < 2 ? 20u : rsdp.Load32(20);
	}

	private static bool ChecksumValid(Pointer address, uint length)
	{
		var sum = 0u;
		for (var offset = 0u; offset < length; offset++)
			sum += address.Load8(offset);
		return (sum & 0xFF) == 0;
	}

	private static bool IsPhysicalRangeValid(ulong address, ulong size)
		=> BootPhysicalRange.IsValid(address, size);

	private static bool RangesOverlap(ulong firstStart, ulong firstEnd, ulong secondStart, ulong secondEnd)
		=> firstStart < secondEnd && secondStart < firstEnd;
}
