// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.Intel;

internal interface ICmosReader
{
	byte Read(byte index);
}

internal struct CmosClockSnapshot
{
	internal byte Second;
	internal byte Minute;
	internal byte Hour;
	internal byte Day;
	internal byte Month;
	internal byte Year;
	internal byte Mode;
}

internal static class CmosClock
{
	internal static bool TryRead(ICmosReader reader, out CmosClockSnapshot clock)
	{
		clock = default;

		for (var attempt = 0; attempt < 8; attempt++)
		{
			if ((reader.Read(0x0D) & 0x80) == 0 || !ReadSnapshot(reader, out var first) || !ReadSnapshot(reader, out var second))
				continue;

			if (first.Second != second.Second || first.Minute != second.Minute || first.Hour != second.Hour ||
				first.Day != second.Day || first.Month != second.Month || first.Year != second.Year || first.Mode != second.Mode)
				continue;

			if (TryDecode(ref second))
			{
				clock = second;
				return true;
			}
		}

		return false;
	}

	private static bool ReadSnapshot(ICmosReader reader, out CmosClockSnapshot clock)
	{
		clock = default;
		if ((reader.Read(0x0A) & 0x80) != 0)
			return false;

		clock.Mode = reader.Read(0x0B);
		clock.Second = reader.Read(0x00);
		clock.Minute = reader.Read(0x02);
		clock.Hour = reader.Read(0x04);
		clock.Day = reader.Read(0x07);
		clock.Month = reader.Read(0x08);
		clock.Year = reader.Read(0x09);

		return (reader.Read(0x0A) & 0x80) == 0 && reader.Read(0x0B) == clock.Mode;
	}

	private static bool TryDecode(ref CmosClockSnapshot clock)
	{
		var binary = (clock.Mode & 0x04) != 0;
		var hour24 = (clock.Mode & 0x02) != 0;
		var pm = (clock.Hour & 0x80) != 0;

		if ((hour24 && pm) || !Decode(ref clock.Second, binary) || !Decode(ref clock.Minute, binary) ||
			!Decode(ref clock.Day, binary) || !Decode(ref clock.Month, binary) || !Decode(ref clock.Year, binary))
			return false;

		clock.Hour &= 0x7F;
		if (!Decode(ref clock.Hour, binary) || clock.Second > 59 || clock.Minute > 59 || clock.Month < 1 ||
			clock.Month > 12 || clock.Day < 1 || clock.Day > 31 || clock.Year > 99)
			return false;

		if ((clock.Month == 2 && clock.Day > 29) ||
			((clock.Month == 4 || clock.Month == 6 || clock.Month == 9 || clock.Month == 11) && clock.Day > 30))
			return false;

		if (hour24)
			return clock.Hour < 24;

		if (clock.Hour < 1 || clock.Hour > 12)
			return false;

		clock.Hour = (byte)(clock.Hour % 12 + (pm ? 12 : 0));
		return true;
	}

	private static bool Decode(ref byte value, bool binary)
	{
		if (binary)
			return true;

		if ((value & 0x0F) > 9 || (value >> 4) > 9)
			return false;

		value = (byte)((value >> 4) * 10 + (value & 0x0F));
		return true;
	}
}
