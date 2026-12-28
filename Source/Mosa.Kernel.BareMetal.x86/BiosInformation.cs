// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.Kernel.BareMetal.x86;

internal static class BiosInformation
{
	internal static void Report()
	{
		if (!Debug.IsEnabled)
			return;

		if (Multiboot.Protocol != BootProtocol.MultibootV2 || !Multiboot.V2.TryGetTag(15, out var tag, out var tagSize) || tagSize < 8)
		{
			Debug.WriteLineM1("W", "firmware", "bios.entry_unavailable");
			return;
		}

		var tableLength = tag.Load32(4);
		if (!SmbiosInventory.TryGetMultibootTableRange(tagSize, tableLength, out var tableOffset))
		{
			Debug.WriteLineM1("W", "firmware", "bios.table_unavailable");
			return;
		}

		var tablePointer = tag + tableOffset;
		var table = new byte[tableLength];
		for (var index = 0u; index < tableLength; index++)
			table[index] = tablePointer.Load8(index);

		var includeSerialNumbers = BootOptions.IsValue("firmware-serials", "1");
		if (!SmbiosInventory.TryParse(table, out var inventory, includeSerialNumbers))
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
		if (inventory.HasChassis)
		{
			Debug.WriteLineM1("I", "firmware", "chassis.manufacturer", "value", inventory.ChassisManufacturer);
			Debug.WriteLineM1("I", "firmware", "chassis.version", "value", inventory.ChassisVersion);
			Debug.WriteLineM1("I", "firmware", "chassis.type", "value", inventory.ChassisType);
		}
		else
		{
			Debug.WriteLineM1("W", "firmware", "chassis.unavailable");
		}

		Debug.WriteLineM1("I", "firmware", "inventory.counts", "processors", (ulong)inventory.Processors.Count, "memory_devices", (ulong)inventory.MemoryDevices.Count);
		if (includeSerialNumbers)
		{
			Debug.WriteLineM1("I", "firmware", "system.serial", "value", inventory.SerialNumber);
			Debug.WriteLineM1("I", "firmware", "board.serial", "value", inventory.BoardSerialNumber);
		}

		for (var index = 0; index < inventory.Processors.Count; index++)
		{
			var processor = inventory.Processors[index];
			Debug.WriteLineM1("I", "firmware", "processor.socket", "value", processor.Socket, "index", (ulong)index);
			Debug.WriteLineM1("I", "firmware", "processor.manufacturer", "value", processor.Manufacturer, "index", (ulong)index);
			Debug.WriteLineM1("I", "firmware", "processor.model", "value", processor.Model, "index", (ulong)index);
			Debug.WriteLineM1("I", "firmware", "processor.family", "index", (ulong)index, "code", processor.Family);
			Debug.WriteLineM1("I", "firmware", "processor.cores", "index", (ulong)index, "count", processor.CoreCount);
			Debug.WriteLineM1("I", "firmware", "processor.enabled_cores", "index", (ulong)index, "count", processor.EnabledCoreCount);
			Debug.WriteLineM1("I", "firmware", "processor.threads", "index", (ulong)index, "count", processor.ThreadCount);
			Debug.WriteLineM1("I", "firmware", "processor.maximum_speed", "index", (ulong)index, "mhz", processor.MaximumMHz);
			Debug.WriteLineM1("I", "firmware", "processor.current_speed", "index", (ulong)index, "mhz", processor.CurrentMHz);
			if (includeSerialNumbers)
				Debug.WriteLineM1("I", "firmware", "processor.serial", "value", processor.SerialNumber, "index", (ulong)index);
		}

		for (var index = 0; index < inventory.MemoryDevices.Count; index++)
		{
			var memory = inventory.MemoryDevices[index];
			Debug.WriteLineM1("I", "firmware", "memory.locator", "value", memory.Locator, "index", (ulong)index);
			Debug.WriteLineM1("I", "firmware", "memory.manufacturer", "value", memory.Manufacturer, "index", (ulong)index);
			Debug.WriteLineM1("I", "firmware", "memory.part_number", "value", memory.PartNumber, "index", (ulong)index);
			Debug.WriteLineM1("I", "firmware", "memory.capacity", "index", (ulong)index, "size_kib", memory.SizeKiB);
			Debug.WriteLineM1("I", "firmware", "memory.capacity_known", "index", (ulong)index, "known", memory.SizeKnown ? 1UL : 0UL);
			Debug.WriteLineM1("I", "firmware", "memory.type", "index", (ulong)index, "type", memory.Type);
			Debug.WriteLineM1("I", "firmware", "memory.form_factor", "index", (ulong)index, "value", memory.FormFactor);
			Debug.WriteLineM1("I", "firmware", "memory.speed", "index", (ulong)index, "rated_speed", memory.Speed);
			if (includeSerialNumbers)
				Debug.WriteLineM1("I", "firmware", "memory.serial", "value", memory.SerialNumber, "index", (ulong)index);
		}
	}
}
