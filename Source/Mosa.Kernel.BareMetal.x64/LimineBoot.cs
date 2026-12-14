// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

public static class LimineBoot
{
	public static void Initialize(ulong request)
	{
		Native.Out8(0x3f9, 0);
		Native.Out8(0x3fb, 0x80);
		Native.Out8(0x3f8, 1);
		Native.Out8(0x3f9, 0);
		Native.Out8(0x3fb, 3);
		Native.Out8(0x3fa, 0xc7);
		Native.Out8(0x3fc, 3);
		var response = Read64(request + 40);
		var memoryMap = Read64(request + 88);
		if (memoryMap == 0 || Read64(memoryMap + 8) == 0 || Read64(memoryMap + 16) == 0)
		{
			Write("MOSA X64 ERROR: NO MEMORY MAP\r\n");
		}
		else if (!DrawMessage(response))
		{
			Write("MOSA X64 ERROR: UNSUPPORTED FRAMEBUFFER\r\n");
		}
		else
		{
			Write("MOSA X64 MANAGED BOOT OK\r\n");
			Write("MOSA X64: APPLICATION STARTUP IS NOT IMPLEMENTED\r\n");
		}
		while (true)
			Native.Hlt();
	}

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
