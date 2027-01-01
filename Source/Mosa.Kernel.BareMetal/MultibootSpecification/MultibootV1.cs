// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.MultibootSpecification;

/// <summary>
/// Provides bounded access to a Multiboot v1 boot information structure.
/// </summary>
public readonly struct MultibootV1
{
	public const uint Magic = 0x2BADB002;
	public const uint HeaderMagic = 0x1BADB002;

	private const uint FlagsMemory = 1u << 0;
	private const uint FlagsCommandLine = 1u << 2;
	private const uint FlagsModules = 1u << 3;
	private const uint FlagsMemoryMap = 1u << 6;
	private const uint FlagsBootloaderName = 1u << 9;
	private const uint FlagsFramebuffer = 1u << 12;
	private const uint BaseInformationSize = 88;
	private const uint FramebufferInformationSize = 116;
	private const uint MaximumMemoryMapSize = 0x10000;
	private const uint MaximumStringLength = 0x10000;
	private const uint MinimumMemoryMapEntrySize = 20;

	private readonly Pointer pointer;

	public bool IsAvailable => BootPhysicalRange.IsValid(pointer.ToUInt64(), BaseInformationSize);

	public uint Flags => IsAvailable ? pointer.Load32(0) : 0;

	public uint MemoryLower => HasFlag(FlagsMemory) ? pointer.Load32(4) : 0;

	public uint MemoryUpper => HasFlag(FlagsMemory) ? pointer.Load32(8) : 0;

	public Pointer CommandLine => GetPointer(16, FlagsCommandLine);

	public uint ModulesCount => HasFlag(FlagsModules) ? pointer.Load32(20) : 0;

	public Pointer Modules => GetPointer(24, FlagsModules);

	public uint MemoryMapLength => HasFlag(FlagsMemoryMap) ? pointer.Load32(44) : 0;

	public Pointer MemoryMap => GetPointer(48, FlagsMemoryMap);

	public Pointer BootloaderName => GetPointer(64, FlagsBootloaderName);

	public uint MemoryMapEntries => TryValidateMemoryMap(out _, out _) ? ValidateMemoryMapEntries() : 0;

	public MultibootV1(Pointer pointer)
	{
		this.pointer = pointer;
	}

	public bool HasFlag(uint flag) => IsAvailable && (Flags & flag) != 0;

	public bool TryGetFramebufferResolution(out uint width, out uint height)
	{
		width = 0;
		height = 0;
		if (!HasFlag(FlagsFramebuffer) || !BootPhysicalRange.IsValid(pointer.ToUInt64(), FramebufferInformationSize) || pointer.Load8(109) > 1)
			return false;

		width = pointer.Load32(100);
		height = pointer.Load32(104);
		return width != 0 && height != 0;
	}

	public bool TryGetMemoryMap(out Pointer map, out uint length)
	{
		if (!TryValidateMemoryMap(out map, out length))
			return false;

		return ValidateMemoryMapEntries() != 0;
	}

	public bool TryGetMemoryMapEntry(uint index, out MultibootV1MemoryMapEntry entry)
	{
		entry = default;
		if (!TryValidateMemoryMap(out var map, out var length))
			return false;

		var offset = 0u;
		var current = 0u;
		while (offset < length)
		{
			var record = map + offset;
			var entrySize = record.Load32();
			if (current == index)
			{
				entry = new MultibootV1MemoryMapEntry(record + 4, entrySize);
				return true;
			}

			current++;
			offset += entrySize + 4;
		}

		return false;
	}

	public bool IsRangeAvailableToKernel(Pointer address, ulong size)
	{
		if (!IsAvailable || !BootPhysicalRange.IsValid(address.ToUInt64(), size))
			return false;

		var start = address.ToUInt64();
		var end = start + size;

		var informationSize = HasFlag(FlagsFramebuffer) ? FramebufferInformationSize : BaseInformationSize;
		if (!BootPhysicalRange.IsValid(pointer.ToUInt64(), informationSize) ||
			RangesOverlap(start, end, pointer.ToUInt64(), pointer.ToUInt64() + informationSize))
			return false;

		if (HasFlag(FlagsModules) && OverlapsModules(start, end))
			return false;

		if (!TryGetMemoryMap(out var map, out var length) ||
			!BootPhysicalRange.IsValid(map.ToUInt64(), length) ||
			RangesOverlap(start, end, map.ToUInt64(), map.ToUInt64() + length))
			return false;

		if (!IsOptionalStringValid(CommandLine) || !IsOptionalStringValid(BootloaderName) ||
			OverlapsString(start, end, CommandLine) || OverlapsString(start, end, BootloaderName) ||
			OverlapsFramebuffer(start, end))
			return false;

		var found = false;
		for (var index = 0u; index < ValidateMemoryMapEntries(); index++)
		{
			if (!TryGetMemoryMapEntry(index, out var memory))
				return false;

			var entryStart = memory.BaseAddress;
			var entryLength = memory.Length;
			if (entryLength == 0 || entryStart > ulong.MaxValue - entryLength)
				return false;
			if (start >= entryStart && start - entryStart <= entryLength && size <= entryLength - (start - entryStart))
			{
				if (memory.Type != 1)
					return false;
				found = true;
			}
			else if (start < entryStart + entryLength && entryStart < end)
				return false;
		}

		return found;
	}

	private bool TryValidateMemoryMap(out Pointer map, out uint length)
	{
		map = Pointer.Zero;
		length = 0;
		if (!HasFlag(FlagsMemoryMap))
			return false;

		length = pointer.Load32(44);
		map = GetPointer(48, FlagsMemoryMap);
		if (map.IsNull || length < MinimumMemoryMapEntrySize + 4 || length > MaximumMemoryMapSize ||
			!BootPhysicalRange.IsValid(map.ToUInt64(), length))
		{
			map = Pointer.Zero;
			length = 0;
			return false;
		}

		var offset = 0u;
		while (offset < length)
		{
			if (length - offset < MinimumMemoryMapEntrySize + 4)
			{
				map = Pointer.Zero;
				length = 0;
				return false;
			}

			var entrySize = (map + offset).Load32();
			if (entrySize < MinimumMemoryMapEntrySize || entrySize > length - offset - 4)
			{
				map = Pointer.Zero;
				length = 0;
				return false;
			}

			offset += entrySize + 4;
		}

		return offset == length;
	}

	private uint ValidateMemoryMapEntries()
	{
		if (!TryValidateMemoryMap(out var map, out var length))
			return 0;

		var count = 0u;
		var offset = 0u;
		while (offset < length)
		{
			count++;
			offset += (map + offset).Load32() + 4;
		}

		return count;
	}

	private bool OverlapsModules(ulong start, ulong end)
	{
		var count = ModulesCount;
		if (count == 0)
			return false;

		var modules = Modules;
		if (modules.IsNull || count > 1024 || !BootPhysicalRange.IsValid(modules.ToUInt64(), (ulong)count * 16))
			return true;
		if (RangesOverlap(start, end, modules.ToUInt64(), modules.ToUInt64() + (ulong)count * 16))
			return true;

		for (var index = 0u; index < count; index++)
		{
			var module = modules + index * 16;
			var moduleStart = module.Load32();
			var moduleEnd = module.Load32(4);
			var commandLine = new Pointer(module.Load32(8));
			if (moduleEnd <= moduleStart || !BootPhysicalRange.IsValid(moduleStart, moduleEnd - moduleStart) ||
				RangesOverlap(start, end, moduleStart, moduleEnd) || !IsOptionalStringValid(commandLine) ||
				OverlapsString(start, end, commandLine))
				return true;
		}

		return false;
	}

	private bool OverlapsFramebuffer(ulong start, ulong end)
	{
		if (!HasFlag(FlagsFramebuffer))
			return false;
		if (!BootPhysicalRange.IsValid(pointer.ToUInt64(), FramebufferInformationSize))
			return true;
		var address = pointer.Load64(88);
		var pitch = pointer.Load32(96);
		var height = pointer.Load32(104);
		var size = (ulong)pitch * height;
		if (size == 0 || !BootPhysicalRange.IsValid(address, size))
			return true;
		return RangesOverlap(start, end, address, address + size);
	}

	private static bool IsOptionalStringValid(Pointer value)
		=> value.IsNull || NullTerminatedStringLength(value) != 0;

	private static bool OverlapsString(ulong start, ulong end, Pointer value)
	{
		if (value.IsNull)
			return false;
		var address = value.ToUInt64();
		var length = NullTerminatedStringLength(value);
		return length == 0 || !BootPhysicalRange.IsValid(address, length) || RangesOverlap(start, end, address, address + length);
	}

	private static uint NullTerminatedStringLength(Pointer value)
	{
		for (var index = 0u; index < MaximumStringLength; index++)
		{
			if (!BootPhysicalRange.IsValid(value.ToUInt64() + index, 1))
				return 0;
			if (value.Load8(index) == 0)
				return index + 1;
		}

		return 0;
	}

	private static bool RangesOverlap(ulong firstStart, ulong firstEnd, ulong secondStart, ulong secondEnd)
		=> firstStart < secondEnd && secondStart < firstEnd;

	private Pointer GetPointer(int offset, uint flag)
		=> HasFlag(flag) ? new Pointer(pointer.Load32(offset)) : Pointer.Zero;
}
