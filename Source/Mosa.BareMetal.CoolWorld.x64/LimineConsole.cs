// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Fonts;
using Mosa.Runtime.x64;

namespace Mosa.BareMetal.CoolWorld.x64;

internal static class LimineConsole
{
	private static ulong address, pitch;
	private static int columns, rows, column, row;
	private static uint white;
	private static ASC16Font font;
	private static bool leftShift, rightShift, caps, capsDown, extended;

	public static int MaximumInputLength => columns - 3;

	private static ulong Read64(ulong location) => Native.Get32(location) | ((ulong)Native.Get32(location + 4) << 32);

	public static bool Initialize(ulong request)
	{
		var response = Read64(request + 40);
		if (response == 0 || Read64(response + 8) == 0 || Read64(response + 16) == 0)
			return false;
		var framebuffer = Read64(Read64(response + 16));
		if (framebuffer == 0)
			return false;
		address = Read64(framebuffer);
		var width = Read64(framebuffer + 8);
		var height = Read64(framebuffer + 16);
		pitch = Read64(framebuffer + 24);
		if (address == 0 || width < 80 || height < 32 || width > 16384 || height > 16384 || pitch < width * 4 || pitch > 1048576
			|| address + pitch * height < address || Native.Get16(framebuffer + 32) != 32 || Native.Get8(framebuffer + 34) != 1)
			return false;
		var rs = Native.Get8(framebuffer + 35);
		var rp = Native.Get8(framebuffer + 36);
		var gs = Native.Get8(framebuffer + 37);
		var gp = Native.Get8(framebuffer + 38);
		var bs = Native.Get8(framebuffer + 39);
		var bp = Native.Get8(framebuffer + 40);
		if (rs == 0 || rs > 8 || gs == 0 || gs > 8 || bs == 0 || bs > 8 || rs + rp > 32 || gs + gp > 32 || bs + bp > 32)
			return false;
		var r = ((1u << rs) - 1) << rp;
		var g = ((1u << gs) - 1) << gp;
		var b = ((1u << bs) - 1) << bp;
		if ((r & g) != 0 || (r & b) != 0 || (g & b) != 0)
			return false;
		white = r | g | b;
		columns = (int)(width / 8);
		rows = (int)(height / 16);
		font = new ASC16Font();
		Clear();
		return true;
	}

	public static void Clear()
	{
		for (var y = 0; y < rows * 16; y++)
			for (var x = 0; x < columns * 8; x++)
				Native.Set32(address + (ulong)y * pitch + (ulong)x * 4, 0);
		column = 0;
		row = 0;
	}

	private static void Draw(char c)
	{
		for (var y = 0; y < 16; y++)
		{
			var bits = font.GetRow(c, y);
			for (var x = 0; x < 8; x++)
				Native.Set32(address + (ulong)(row * 16 + y) * pitch + (ulong)(column * 8 + x) * 4, (bits & (0x80 >> x)) != 0 ? white : 0);
		}
	}

	public static void Write(char c)
	{
		if (c == '\n')
		{
			Serial('\r');
			Serial('\n');
			column = 0;
			row++;
		}
		else if (c == '\b')
		{
			if (column > 0)
			{
				column--;
				Draw(' ');
				Serial('\b');
				Serial(' ');
				Serial('\b');
			}
		}
		else if (c >= ' ' && c <= '~')
		{
			Draw(c);
			Serial(c);
			column++;
			if (column == columns)
			{
				column = 0;
				row++;
			}
		}
		if (row >= rows)
		{
			for (var y = 0; y < (rows - 1) * 16; y++)
				for (var x = 0; x < columns * 8; x++)
					Native.Set32(address + (ulong)y * pitch + (ulong)x * 4, Native.Get32(address + (ulong)(y + 16) * pitch + (ulong)x * 4));
			row = rows - 1;
			for (var x = 0; x < columns; x++)
			{
				column = x;
				Draw(' ');
			}
			column = 0;
		}
	}

	public static void Write(string text)
	{
		for (var i = 0; i < text.Length; i++)
			Write(text[i]);
	}

	public static void Serial(char c)
	{
		while ((Native.In8(0x3fd) & 0x20) == 0)
			Native.Nop();
		Native.Out8(0x3f8, (byte)c);
	}

	public static char ReadKey()
	{
		const string normal = "\0\0" + "1234567890-=\b\tqwertyuiop[]\n\0asdfghjkl;'`\0\\zxcvbnm,./\0*\0 ";
		const string shifted = "\0\0" + "!@#$%^&*()_+\b\tQWERTYUIOP{}\n\0ASDFGHJKL:\"~\0|ZXCVBNM<>?\0*\0 ";
		while (true)
		{
			var status = Native.In8(0x64);
			if ((status & 1) == 0)
			{
				Native.Nop();
				continue;
			}
			var code = Native.In8(0x60);
			if ((status & 0x20) != 0)
				continue;
			if (code == 0xe0 || code == 0xe1)
			{
				extended = true;
				continue;
			}
			if (extended)
			{
				extended = false;
				continue;
			}
			if (code == 0x2a)
			{
				leftShift = true;
				continue;
			}
			if (code == 0x36)
			{
				rightShift = true;
				continue;
			}
			if (code == 0xaa)
			{
				leftShift = false;
				continue;
			}
			if (code == 0xb6)
			{
				rightShift = false;
				continue;
			}
			if (code == 0x3a)
			{
				if (!capsDown)
					caps = !caps;
				capsDown = true;
				continue;
			}
			if (code == 0xba)
			{
				capsDown = false;
				continue;
			}
			if ((code & 0x80) != 0 || code >= normal.Length)
				continue;
			var c = normal[code];
			if (leftShift || rightShift)
				c = shifted[code];
			if (caps && c >= 'a' && c <= 'z')
				c = (char)(c - 32);
			else if (caps && c >= 'A' && c <= 'Z')
				c = (char)(c + 32);
			if (c >= ' ' || c == '\n' || c == '\b')
				return c;
		}
	}
}
