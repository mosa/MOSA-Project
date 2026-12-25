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
			Debug.WriteLineM1("I", "firmware", "board.manufacturer", "value", inventory.BoardManufacturer);
			Debug.WriteLineM1("I", "firmware", "board.product", "value", inventory.BoardProduct);
			Debug.WriteLineM1("I", "firmware", "board.version", "value", inventory.BoardVersion);
			Debug.WriteLineM1("I", "firmware", "inventory.counts", "processors", (ulong)inventory.Processors.Count, "memory_devices", (ulong)inventory.MemoryDevices.Count);

			for (var index = 0; index < inventory.Processors.Count; index++)
			{
				var processor = inventory.Processors[index];
				Debug.WriteLineM1("I", "firmware", "processor.model", "value", processor.Model, "index", (ulong)index);
				Debug.WriteLineM1("I", "firmware", "processor.maximum_speed", "index", (ulong)index, "mhz", processor.MaximumMHz);
				Debug.WriteLineM1("I", "firmware", "processor.current_speed", "index", (ulong)index, "mhz", processor.CurrentMHz);
			}

			for (var index = 0; index < inventory.MemoryDevices.Count; index++)
			{
				var memory = inventory.MemoryDevices[index];
				Debug.WriteLineM1("I", "firmware", "memory.locator", "value", memory.Locator, "index", (ulong)index);
				Debug.WriteLineM1("I", "firmware", "memory.manufacturer", "value", memory.Manufacturer, "index", (ulong)index);
				Debug.WriteLineM1("I", "firmware", "memory.capacity", "index", (ulong)index, "size_kib", memory.SizeKiB);
				Debug.WriteLineM1("I", "firmware", "memory.capacity_known", "index", (ulong)index, "known", memory.SizeKnown ? 1UL : 0UL);
				Debug.WriteLineM1("I", "firmware", "memory.type", "index", (ulong)index, "type", memory.Type);
				Debug.WriteLineM1("I", "firmware", "memory.form_factor", "index", (ulong)index, "value", memory.FormFactor);
				Debug.WriteLineM1("I", "firmware", "memory.speed", "index", (ulong)index, "rated_speed", memory.Speed);
			}

			return;
		}

		Debug.WriteLineM1("W", "firmware", "bios.entry_unavailable");
	}
}
