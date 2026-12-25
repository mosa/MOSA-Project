// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.x64;

internal static class BiosInformation
{
	internal static void Report()
	{
		if (!Debug.IsEnabled)
			return;

		var time = PlatformPlug.GetTime();
		Debug.WriteLineM1("I", "firmware", "clock.date", "value", time.Year + "-" + time.Month + "-" + time.Day);
		Debug.WriteLineM1("I", "firmware", "clock.time", "value", time.Hour + ":" + time.Minute + ":" + time.Second);

		for (var address = 0xF0000UL; address <= 0x100000 - 31; address += 16)
		{
			if (!LimineBoot.TryGetFirmwareRange(address, 31, out var pointer) || pointer.Load32() != 0x5F4D535F)
				continue;

			var entryLength = pointer.Load8(5);
			if (entryLength < 31 || !LimineBoot.TryGetFirmwareRange(address, entryLength, out pointer))
				continue;
			var entry = new byte[entryLength];
			for (var index = 0u; index < entryLength; index++)
				entry[index] = pointer.Load8(index);
			if (!SmbiosInventory.TryGetTableRange(entry, out _, out _))
				continue;

			if (!LimineBoot.TryGetSmbiosTableRange(entry, out var tablePointer, out var tableLength))
			{
				Debug.WriteLineM1("W", "firmware", "bios.table_unavailable");
				return;
			}

			var table = new byte[tableLength];
			for (var index = 0u; index < tableLength; index++)
				table[index] = tablePointer.Load8(index);
			if (!SmbiosInventory.TryParse(table, out var inventory))
			{
				Debug.WriteLineM1("W", "firmware", "bios.table_invalid");
				return;
			}

			Debug.WriteLineM1("I", "firmware", "bios.vendor", "value", inventory.BiosVendor);
			Debug.WriteLineM1("I", "firmware", "bios.version", "value", inventory.BiosVersion);
			Debug.WriteLineM1("I", "firmware", "bios.release", "date", inventory.BiosDate);
			Debug.WriteLineM1("I", "firmware", "system.manufacturer", "value", inventory.Manufacturer);
			Debug.WriteLineM1("I", "firmware", "system.product", "value", inventory.Product);
			Debug.WriteLineM1("I", "firmware", "system.version", "version", inventory.Version);
			return;
		}
		Debug.WriteLineM1("W", "firmware", "bios.entry_unavailable");
	}
}
