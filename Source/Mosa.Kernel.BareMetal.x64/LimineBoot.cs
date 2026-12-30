// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

public static class LimineBoot
{
	private const ulong BootReserveSize = 16 * 1024 * 1024;
	private const ulong InitialHeapSize = 64 * 1024 * 1024;
	private const ulong MinimumPhysicalAddress = 24 * 1024 * 1024;
	private static ulong memoryMapResponse;
	private static ulong framebufferResponse;
	private static ulong directMapOffset;
	private static ulong rsdpResponse;
	private static ulong smpResponse;
	private static bool smpRequested;
	private static ulong bootReserveAddress;
	private static ulong initialHeapAddress;

	internal static ulong BootReserveAddress => bootReserveAddress;
	internal static ulong BootReservedSize => BootReserveSize;
	internal static ulong InitialHeapAddress => initialHeapAddress;
	internal static ulong DirectMapOffset => directMapOffset;
	internal static Pointer FramebufferResponse => new(framebufferResponse);
	internal static bool SmpRequested => smpRequested;

	public static void Initialize(ulong request)
	{
		InitializeSerial();
		Write("M1 D boot initialize.begin arch=x64\r\n");
		Native.Cli();
		SSE.Setup();
		BootSettings.EnableDebugOutput = true;

		if (!InitializeRequest(request))
		{
			Write("MOSA X64 ERROR: INVALID LIMINE MEMORY MAP OR HHDM\r\n");
			Halt();
		}

		framebufferResponse = Read64(request + 40);
		if (!DrawMessage(framebufferResponse))
		{
			Write("MOSA X64 ERROR: UNSUPPORTED FRAMEBUFFER\r\n");
			Halt();
		}

		Write("MOSA X64 MANAGED BOOT OK\r\n");
		StartUp.Initialize(new Pointer(request));
		Write("MOSA X64 ERROR: KERNEL STARTUP RETURNED\r\n");
		Halt();
	}

	internal static bool IsBootMemoryRangeAvailable(Pointer address, ulong size)
	{
		if (size == 0 || address.ToUInt64() > ulong.MaxValue - size || memoryMapResponse == 0)
			return false;

		var end = address.ToUInt64() + size;
		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		if (entries == 0)
			return false;

		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0 || Read64(entry + 16) != 0)
				continue;
			var start = Read64(entry);
			var length = Read64(entry + 8);
			if (length <= ulong.MaxValue - start && address.ToUInt64() >= start && end <= start + length)
				return true;
		}
		return false;
	}

	internal static bool IsDeviceMemoryRangeAllowed(ulong address, ulong size)
	{
		if (memoryMapResponse == 0 || !BootMemoryMapMath.IsDeviceRangeAllowed(address, size, 0, 1))
			return false;

		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		if (entries == 0 || count > int.MaxValue)
			return false;

		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0)
				return false;

			var start = Read64(entry);
			var length = Read64(entry + 8);
			if (length > ulong.MaxValue - start ||
				(Read64(entry + 16) != 1 && !BootMemoryMapMath.IsDeviceRangeAllowed(address, size, start, length)))
				return false;
		}

		return true;
	}

	internal static Pointer GetVirtualAddressFromPhysical(Pointer address)
	{
		var physical = address.ToUInt64();
		return physical > ulong.MaxValue - directMapOffset ? Pointer.Zero : new Pointer(physical + directMapOffset);
	}

	[NoSafePoint]
	internal static bool IsBootloaderMemoryReleaseProtected(Pointer page, uint pageCount)
		=> IsBootloaderRangeProtected(page.ToUInt64(), (ulong)pageCount * Page.Size);

	[NoSafePoint]
	internal static bool IsBootloaderRangeProtected(ulong start, ulong size)
	{
		if (memoryMapResponse == 0 || size == 0 || start > ulong.MaxValue - size)
			return true;

		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		if (entries == 0)
			return true;
		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0)
				return true;
			if (Read64(entry + 16) != 5)
				continue;
			var regionStart = Read64(entry);
			var regionSize = Read64(entry + 8);
			if (BootloaderMemoryRange.OverlapsOrInvalid(start, size, regionStart, regionSize))
				return true;
		}
		return false;
	}

	internal static bool TryGetRsdpAddress(out ulong address)
	{
		address = 0;
		if (rsdpResponse == 0)
			return false;

		var virtualAddress = Read64(rsdpResponse + 8);
		if (virtualAddress < directMapOffset)
			return false;

		address = virtualAddress - directMapOffset;
		return address != 0;
	}

	internal static bool TryGetSmpResponse(out Pointer pointer)
	{
		return TryGetBootloaderRange(smpResponse, 32, out pointer);
	}

	internal static bool TryGetBootloaderRange(ulong virtualAddress, uint size, out Pointer pointer)
	{
		pointer = Pointer.Zero;
		if (virtualAddress < directMapOffset)
			return false;
		var address = virtualAddress - directMapOffset;
		if (!TryGetFirmwareRange(address, size, out var mapped) || mapped.ToUInt64() != virtualAddress)
			return false;

		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0 || Read64(entry + 16) != 5)
				continue;
			var start = Read64(entry);
			var length = Read64(entry + 8);
			if (address >= start && address - start <= length && size <= length - (address - start))
			{
				pointer = mapped;
				return true;
			}
		}
		return false;
	}

	internal static bool TryGetFirmwareRange(ulong address, uint size, out Pointer pointer)
		=> TryGetFirmwareRange(address, size, false, out pointer);

	internal static bool TryGetSmbiosTableRange(byte[] entry, out Pointer pointer, out uint length)
	{
		pointer = Pointer.Zero;
		return SmbiosInventory.TryGetTableRange(entry, out var address, out length)
			&& TryGetFirmwareRange(address, length, true, out pointer);
	}

	private static bool TryGetFirmwareRange(ulong address, uint size, bool validatedSmbiosTable, out Pointer pointer)
	{
		pointer = Pointer.Zero;
		if (memoryMapResponse == 0 || address == 0 || size == 0 || address > 0x000FFFFFFFFFFFFFUL - size)
			return false;

		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		var found = false;
		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0)
				return false;
			var type = Read64(entry + 16);
			if (!BootloaderMemoryRange.IsFirmwareReadable(type, address, size) && !(validatedSmbiosTable && type == 1))
				continue;
			var start = Read64(entry);
			var length = Read64(entry + 8);
			if (address >= start && address - start <= length && size <= length - (address - start))
			{
				found = true;
				break;
			}
		}
		if (!found)
			return false;

		var last = (address + size - 1) & ~0xFFFUL;
		for (var page = address & ~0xFFFUL; ; page += 0x1000)
		{
			var virtualPage = GetVirtualAddressFromPhysical(new Pointer(page));
			if (virtualPage.IsNull || !PageTable.TryGetPhysicalAddressFromVirtual(virtualPage, out var mapped) || mapped.ToUInt64() != page)
				return false;
			if (page == last)
				break;
		}
		pointer = GetVirtualAddressFromPhysical(new Pointer(address));
		return !pointer.IsNull;
	}

	internal static uint GetImportMemoryMapEntryCount()
	{
		if (memoryMapResponse == 0)
			Debug.Fatal();
		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		if (entries == 0 || count > int.MaxValue)
			Debug.Fatal();
		var required = 0u;
		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0)
				Debug.Fatal();
			var start = Read64(entry);
			var length = Read64(entry + 8);
			if (length != 0 && start <= ulong.MaxValue - length)
				required++;
		}
		return required;
	}

	internal static void ImportMemoryMap()
	{
		if (memoryMapResponse == 0)
			Debug.Fatal();

		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0)
				Debug.Fatal();
			var start = Read64(entry);
			var length = Read64(entry + 8);
			if (length == 0 || length > ulong.MaxValue - start)
				continue;
			var isAvailable = Read64(entry + 16) == 0;
			var type = isAvailable ? BootMemoryType.Available : BootMemoryType.Reserved;
			BootMemoryMap.SetMemoryMap(new Pointer(start), length, type);
			if (isAvailable)
				BootMemoryMap.SetPhysicalMemoryEnd(new Pointer(start + length));
		}
	}

	private static bool InitializeRequest(ulong request)
	{
		if (request == 0)
			return false;

		memoryMapResponse = Read64(request + 88);
		var directMapResponse = Read64(request + 136);
		rsdpResponse = Read64(request + 184);
		smpRequested = Read64(request + 192) == 0xc7b1dd30df4c8b88UL && Read64(request + 200) == 0x0a82e883a194f07bUL &&
			Read64(request + 208) == 0x95a67b819a1b857eUL && Read64(request + 216) == 0xa0b61b723b6a73e0UL;
		smpResponse = Read64(request + 232);
		if (memoryMapResponse == 0 || directMapResponse == 0)
			return false;
		directMapOffset = Read64(directMapResponse + 8);
		var count = Read64(memoryMapResponse + 8);
		var entries = Read64(memoryMapResponse + 16);
		if (directMapOffset == 0 || count == 0 || count > 4096 || entries == 0)
			return false;

		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0 || Read64(entry + 16) != 0)
				continue;
			var start = Read64(entry);
			var length = Read64(entry + 8);
			if (length > ulong.MaxValue - start)
				continue;
			var candidate = start < MinimumPhysicalAddress ? MinimumPhysicalAddress : start;
			candidate = (candidate + 0xFFF) & ~0xFFFUL;
			var required = BootReserveSize + InitialHeapSize;
			if (candidate <= ulong.MaxValue - required && candidate + required <= start + length &&
				candidate + required <= ulong.MaxValue - directMapOffset)
			{
				bootReserveAddress = candidate;
				initialHeapAddress = candidate + BootReserveSize;
				return true;
			}
		}

		return false;
	}

	private static void InitializeSerial()
	{
		Native.Out8(0x3f9, 0);
		Native.Out8(0x3fb, 0x80);
		Native.Out8(0x3f8, 1);
		Native.Out8(0x3f9, 0);
		Native.Out8(0x3fb, 3);
		Native.Out8(0x3fa, 0xc7);
		Native.Out8(0x3fc, 3);
	}

	private static void Halt()
	{
		while (true)
			Native.Hlt();
	}

	[NoSafePoint]
	private static ulong Read64(ulong address)
	{
		return Native.Get32(address) | ((ulong)Native.Get32(address + 4) << 32);
	}

	private static bool DrawMessage(ulong response)
	{
		if (response == 0 || Read64(response + 8) == 0)
		{
			Write("FRAMEBUFFER RESPONSE MISSING\r\n");
			return false;
		}
		var list = Read64(response + 16);
		if (list == 0)
		{
			Write("FRAMEBUFFER LIST MISSING\r\n");
			return false;
		}
		var framebuffer = Read64(list);
		if (framebuffer == 0)
		{
			Write("FRAMEBUFFER ENTRY MISSING\r\n");
			return false;
		}

		var address = Read64(framebuffer);
		var width = Read64(framebuffer + 8);
		var height = Read64(framebuffer + 16);
		var pitch = Read64(framebuffer + 24);
		if (address == 0 || width < 304 || height < 30 || width > 16384 || height > 16384
			|| Native.Get16(framebuffer + 32) != 32 || Native.Get8(framebuffer + 34) != 1
			|| pitch < width * 4 || pitch > 1048576 || address + pitch * height < address)
		{
			Write("FRAMEBUFFER GEOMETRY UNSUPPORTED\r\n");
			return false;
		}

		var redSize = Native.Get8(framebuffer + 35);
		var redShift = Native.Get8(framebuffer + 36);
		var greenSize = Native.Get8(framebuffer + 37);
		var greenShift = Native.Get8(framebuffer + 38);
		var blueSize = Native.Get8(framebuffer + 39);
		var blueShift = Native.Get8(framebuffer + 40);
		if (redSize == 0 || redSize > 8 || greenSize == 0 || greenSize > 8 || blueSize == 0 || blueSize > 8
			|| redShift + redSize > 32 || greenShift + greenSize > 32 || blueShift + blueSize > 32)
		{
			Write("FRAMEBUFFER MASK SIZE UNSUPPORTED\r\n");
			WriteHex(redSize);
			WriteHex(redShift);
			WriteHex(greenSize);
			WriteHex(greenShift);
			WriteHex(blueSize);
			WriteHex(blueShift);
			Write("\r\n");
			return false;
		}
		var red = ((1u << redSize) - 1) << redShift;
		var green = ((1u << greenSize) - 1) << greenShift;
		var blue = ((1u << blueSize) - 1) << blueShift;
		if ((red & green) != 0 || (red & blue) != 0 || (green & blue) != 0)
		{
			Write("FRAMEBUFFER MASK OVERLAP\r\n");
			return false;
		}
		var white = red | green | blue;

		const string message = "MOSA X64 MANAGED BOOT OK";
		for (var character = 0; character < message.Length; character++)
		{
			var glyph = Glyph(message[character]);
			for (var y = 0; y < 14; y++)
			{
				for (var x = 0; x < 12; x++)
				{
					var column = x / 2;
					var bit = (y / 2) * 5 + column;
					var color = column < 5 && ((glyph >> bit) & 1) != 0 ? white : 0u;
					Native.Set32(address + (ulong)(16 + y) * pitch + (ulong)(16 + character * 12 + x) * 4, color);
				}
			}
		}
		return true;
	}

	private static ulong Glyph(char character)
	{
		return character switch
		{
			'M' => 0b10001_10001_10001_10101_10101_11011_10001UL,
			'O' => 0b01110_10001_10001_10001_10001_10001_01110UL,
			'S' => 0b01110_10001_10000_01110_00001_10001_01110UL,
			'A' => 0b10001_10001_10001_11111_10001_10001_01110UL,
			'X' => 0b10001_10001_01010_00100_01010_10001_10001UL,
			'6' => 0b01110_10001_10001_01111_00001_00010_01100UL,
			'4' => 0b01000_01000_11111_01001_01010_01100_01000UL,
			'N' => 0b10001_11001_10101_10011_10001_10001_10001UL,
			'G' => 0b01110_10001_11101_00001_00001_10001_01110UL,
			'E' => 0b11111_00001_00001_01111_00001_00001_11111UL,
			'D' => 0b01111_10001_10001_10001_10001_10001_01111UL,
			'B' => 0b01111_10001_10001_01111_10001_10001_01111UL,
			'T' => 0b00100_00100_00100_00100_00100_00100_11111UL,
			'K' => 0b10001_01001_00101_00011_00101_01001_10001UL,
			_ => 0
		};
	}

	internal static void WriteConsole(byte value) => Put(value);

	private static void Write(string text)
	{
		for (var i = 0; i < text.Length; i++)
		{
			Put((byte)text[i]);
		}
	}

	private static void WriteHex(uint value)
	{
		const string digits = "0123456789ABCDEF";
		for (var shift = 28; shift >= 0; shift -= 4)
			Put((byte)digits[(int)((value >> shift) & 15)]);
		Put((byte)' ');
	}

	private static void Put(byte value)
	{
		while ((Native.In8(0x3fd) & 0x20) == 0)
			Native.Nop();
		Native.Out8(0x3f8, value);
	}
}
