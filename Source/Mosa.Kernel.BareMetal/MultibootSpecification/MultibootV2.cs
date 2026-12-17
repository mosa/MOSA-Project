// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.MultibootSpecification;

public struct MultibootV2
{
	public const uint Magic = 0x36D76289;

	private readonly Pointer Pointer;

	public readonly bool IsAvailable => !Pointer.IsNull;

	public readonly bool IsLimineBootloader()
	{
		if (!TryGetTag(2, out var name, out var size) || size < 9 ||
			name.Load8(0) != 'L' || name.Load8(1) != 'i' || name.Load8(2) != 'm' ||
			name.Load8(3) != 'i' || name.Load8(4) != 'n' || name.Load8(5) != 'e' || name.Load8(6) != ' ')
			return false;

		for (var index = 7u; index < size; index++)
		{
			var character = name.Load8((int)index);
			if (character == 0)
				return index > 7;
			if (character < 0x20 || character > 0x7E)
				return false;
		}

		return false;
	}

	public Pointer CommandLine => GetEntryValuePointer(1, 12);

	public Pointer BootloaderName => GetEntryValuePointer(2, 8);

	public uint MemoryLower => GetEntryValue32(4, 8);

	public uint MemoryUpper => GetEntryValue32(4, 12);

	private uint MemoryMapSize => GetEntryValue32(6, 4);

	public uint MemoryMapEntrySize => GetEntryValue32(6, 8);

	public uint MemoryMapEntryVersion => GetEntryValue32(6, 12);

	public MultibootV2MemoryMapEntry MemoryMapStart => new(GetStructureEntryPointer(6, 16));

	public uint MemoryMapEntries
	{
		get
		{
			if (MemoryMapEntrySize == 0)
				return 0;

			return (MemoryMapSize - 16) / MemoryMapEntrySize;
		}
	}

	public Pointer FrameBuffer => GetEntryValuePointer(8, 8);

	public uint FrameBufferPitch => GetEntryValue32(8, 12);

	public uint FrameBufferWidth => GetEntryValue32(8, 16);

	public uint FrameBufferHeight => GetEntryValue32(8, 20);

	public byte FrameBufferBitPerPixel => GetEntryValue8(8, 24);

	public byte FrameBufferType => GetEntryValue8(8, 25);

	public Pointer RSDPv1 => GetEntryValuePointer(14, 8);

	public Pointer RSDPv2 => GetEntryValuePointer(15, 8);

	public MultibootV2(Pointer entry)
	{
		Pointer = entry;
	}

	public readonly bool IsRangeAvailableToKernel(Pointer address, ulong size)
	{
		if (Pointer.IsNull || size == 0)
			return false;

		var start = address.ToUInt64();
		if (size > ulong.MaxValue - start)
			return false;
		var end = start + size;

		var totalSize = Pointer.Load32();
		var informationStart = Pointer.ToUInt64();
		if (totalSize < 16 || totalSize > 0x100000 || totalSize > ulong.MaxValue - informationStart)
			return false;
		if (RangesOverlap(start, end, informationStart, informationStart + totalSize))
			return false;

		if (!TryGetTag(6, out var map, out var mapSize) || mapSize < 8)
			return false;

		var entrySize = map.Load32();
		if (entrySize < 24 || map.Load32(4) != 0 || (mapSize - 8) % entrySize != 0)
			return false;

		var foundAvailableRange = false;
		for (var offset = 8u; offset < mapSize; offset += entrySize)
		{
			var entry = map + offset;
			var entryStart = entry.Load64();
			var entrySizeInBytes = entry.Load64(8);
			if (entry.Load32(16) != 1 || start < entryStart || start - entryStart > entrySizeInBytes)
				continue;

			if (size <= entrySizeInBytes - (start - entryStart))
			{
				foundAvailableRange = true;
				break;
			}
		}

		return foundAvailableRange && !OverlapsBootModule(start, end) && !OverlapsFramebuffer(start, end);
	}

	private readonly bool OverlapsBootModule(ulong start, ulong end)
	{
		var totalSize = Pointer.Load32();
		var offset = 8u;
		var foundEndTag = false;
		var foundElfSections = false;
		while (offset <= totalSize - 8)
		{
			var tag = Pointer + offset;
			var type = tag.Load32();
			var size = tag.Load32(4);
			if (size < 8 || size > totalSize - offset)
				return true;

			if (type == 3)
			{
				if (size < 16)
					return true;
				var moduleStart = tag.Load32(8);
				var moduleEnd = tag.Load32(12);
				if (moduleEnd < moduleStart || RangesOverlap(start, end, moduleStart, moduleEnd))
					return true;
			}

			if (type == 8 && size < 32)
				return true;

			if (type == 9)
			{
				if (foundElfSections)
					return true;
				foundElfSections = true;
			}

			if (type == 0)
			{
				if (size != 8)
					return true;
				foundEndTag = true;
				break;
			}
			var alignedSize = (size + 7) & ~7u;
			if (alignedSize > totalSize - offset)
				return true;
			offset += alignedSize;
		}

		return !foundEndTag;
	}

	private readonly bool OverlapsFramebuffer(ulong start, ulong end)
	{
		if (!TryGetTag(8, out var framebuffer, out var size) || size < 20)
			return false;

		var framebufferStart = framebuffer.Load64();
		var framebufferSize = (ulong)framebuffer.Load32(8) * framebuffer.Load32(16);
		if (framebufferSize > ulong.MaxValue - framebufferStart)
			return true;

		return RangesOverlap(start, end, framebufferStart, framebufferStart + framebufferSize);
	}

	private static bool RangesOverlap(ulong firstStart, ulong firstEnd, ulong secondStart, ulong secondEnd)
	{
		return firstStart < secondEnd && secondStart < firstEnd;
	}

	public readonly bool TryGetTag(uint type, out Pointer data, out uint dataSize)
	{
		data = Pointer.Zero;
		dataSize = 0;
		if (Pointer.IsNull)
			return false;

		var totalSize = Pointer.Load32();
		var start = Pointer.ToUInt64();
		var limit = Pointer.Size == 4 ? 0x100000000UL : ulong.MaxValue;
		if (totalSize < 16 || totalSize > 0x100000 || start > limit || totalSize > limit - start)
			return false;

		for (var offset = 8u; offset <= totalSize - 8;)
		{
			var entry = Pointer + offset;
			var entryType = entry.Load32();
			var size = entry.Load32(4);
			if (size < 8 || size > totalSize - offset)
				return false;
			if (entryType == type)
			{
				data = entry + 8;
				dataSize = size - 8;
				return true;
			}
			if (entryType == 0 || size > totalSize - offset - 7)
				return false;
			offset += (size + 7) & ~7u;
		}

		return false;
	}

	private readonly Pointer GetStructurePointer(int type)
	{
		if (Pointer.IsNull)
			return Pointer.Zero;

		for (var at = Pointer + 8; ;)
		{
			var entryType = at.Load32();

			if (entryType == 0)
				return Pointer.Zero;

			if (entryType == type)
				return at;

			var size = at.Load32(4);

			at += (size + 7) & ~7;
		}
	}

	private readonly Pointer GetStructureEntryPointer(int type, int offset)
	{
		var entry = GetStructurePointer(type);

		if (entry.IsNull)
			return Pointer.Zero;

		return entry + offset;
	}

	private readonly uint GetEntryValue32(int type, int offset)
	{
		var entry = GetStructureEntryPointer(type, offset);

		if (entry.IsNull)
			return 0;

		return entry.Load32();
	}

	private readonly byte GetEntryValue8(int type, int offset)
	{
		var entry = GetStructureEntryPointer(type, offset);

		if (entry.IsNull)
			return 0;

		return entry.Load8();
	}

	private readonly Pointer GetEntryValuePointer(int type, int offset)
	{
		var entry = GetStructureEntryPointer(type, offset);

		if (entry.IsNull)
			return Pointer.Zero;

		return entry;
	}
}
