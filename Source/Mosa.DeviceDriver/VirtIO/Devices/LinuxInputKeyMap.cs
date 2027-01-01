// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Keyboard;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>Maps Linux input-event codes to MOSA keys using US layout semantics.</summary>
public static class LinuxInputKeyMap
{
	public static Key Translate(ushort code, bool shift, bool capsLock, bool numLock, bool control, bool alt, bool shifted)
	{
		var key = new Key { Control = control, Alt = alt, Shift = shifted };
		if (TryNavigation(code, ref key))
			return key;
		if (!TryCharacter(code, shift, capsLock, numLock, out var character))
			return null;
		key.KeyType = KeyType.RegularKey;
		key.Character = character;
		return key;
	}

	private static bool TryNavigation(ushort code, ref Key key)
	{
		key.KeyType = code switch
		{
			102 => KeyType.Home,
			103 => KeyType.UpArrow,
			104 => KeyType.PageUp,
			105 => KeyType.LeftArrow,
			106 => KeyType.RightArrow,
			107 => KeyType.End,
			108 => KeyType.DownArrow,
			109 => KeyType.PageDown,
			110 => KeyType.Insert,
			111 => KeyType.Delete,
			59 => KeyType.F1,
			60 => KeyType.F2,
			61 => KeyType.F3,
			62 => KeyType.F4,
			63 => KeyType.F5,
			64 => KeyType.F6,
			65 => KeyType.F7,
			66 => KeyType.F8,
			67 => KeyType.F9,
			68 => KeyType.F10,
			87 => KeyType.F11,
			88 => KeyType.F12,
			_ => KeyType.NoKey,
		};
		return key.KeyType != KeyType.NoKey;
	}

	private static bool TryCharacter(ushort code, bool shift, bool capsLock, bool numLock, out char character)
	{
		character = '\0';
		if (code >= 71 && code <= 83)
		{
			if (!numLock && code != 74 && code != 78)
				return false;
			character = code switch
			{
				71 => '7', 72 => '8', 73 => '9', 74 => '-',
				75 => '4', 76 => '5', 77 => '6', 78 => '+',
				79 => '1', 80 => '2', 81 => '3', 82 => '0', 83 => '.',
				_ => '\0',
			};
			return character != '\0';
		}

		var upper = shift != capsLock;
		switch (code)
		{
			case 1: character = (char)27; return true;
			case 2: character = shift ? '!' : '1'; return true;
			case 3: character = shift ? '@' : '2'; return true;
			case 4: character = shift ? '#' : '3'; return true;
			case 5: character = shift ? '$' : '4'; return true;
			case 6: character = shift ? '%' : '5'; return true;
			case 7: character = shift ? '^' : '6'; return true;
			case 8: character = shift ? '&' : '7'; return true;
			case 9: character = shift ? '*' : '8'; return true;
			case 10: character = shift ? '(' : '9'; return true;
			case 11: character = shift ? ')' : '0'; return true;
			case 12: character = shift ? '_' : '-'; return true;
			case 13: character = shift ? '+' : '='; return true;
			case 14: character = '\b'; return true;
			case 15: character = '\t'; return true;
			case 16: character = upper ? 'Q' : 'q'; return true;
			case 17: character = upper ? 'W' : 'w'; return true;
			case 18: character = upper ? 'E' : 'e'; return true;
			case 19: character = upper ? 'R' : 'r'; return true;
			case 20: character = upper ? 'T' : 't'; return true;
			case 21: character = upper ? 'Y' : 'y'; return true;
			case 22: character = upper ? 'U' : 'u'; return true;
			case 23: character = upper ? 'I' : 'i'; return true;
			case 24: character = upper ? 'O' : 'o'; return true;
			case 25: character = upper ? 'P' : 'p'; return true;
			case 26: character = shift ? '{' : '['; return true;
			case 27: character = shift ? '}' : ']'; return true;
			case 28 or 96: character = '\n'; return true;
			case 30: character = upper ? 'A' : 'a'; return true;
			case 31: character = upper ? 'S' : 's'; return true;
			case 32: character = upper ? 'D' : 'd'; return true;
			case 33: character = upper ? 'F' : 'f'; return true;
			case 34: character = upper ? 'G' : 'g'; return true;
			case 35: character = upper ? 'H' : 'h'; return true;
			case 36: character = upper ? 'J' : 'j'; return true;
			case 37: character = upper ? 'K' : 'k'; return true;
			case 38: character = upper ? 'L' : 'l'; return true;
			case 39: character = shift ? ':' : ';'; return true;
			case 40: character = shift ? '"' : '\''; return true;
			case 41: character = shift ? '~' : '`'; return true;
			case 43: character = shift ? '|' : '\\'; return true;
			case 44: character = upper ? 'Z' : 'z'; return true;
			case 45: character = upper ? 'X' : 'x'; return true;
			case 46: character = upper ? 'C' : 'c'; return true;
			case 47: character = upper ? 'V' : 'v'; return true;
			case 48: character = upper ? 'B' : 'b'; return true;
			case 49: character = upper ? 'N' : 'n'; return true;
			case 50: character = upper ? 'M' : 'm'; return true;
			case 51: character = shift ? '<' : ','; return true;
			case 52: character = shift ? '>' : '.'; return true;
			case 53 or 98: character = shift ? '?' : '/'; return true;
			case 55: character = '*'; return true;
			case 57: character = ' '; return true;
			default: return false;
		}
	}
}
