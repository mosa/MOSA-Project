// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// Discovers firmware processor entries before paging and the boot page allocator are enabled.
/// </summary>
internal static class AcpiProcessorDiscovery
{
	private const uint MaximumTableSize = 0x100000;
	private const uint HeaderSize = 36;
	private const uint RsdtSignature = 0x54445352;
	private const uint XsdtSignature = 0x54445358;
	private const uint MadtSignature = 0x43495041;

	public static void Discover()
	{
		if ((Native.GetCR0() & 0x80000000) != 0)
		{
			Debug.WriteLine("ACPI: processor discovery requires paging disabled");
			return;
		}

		if (!Multiboot.V2.TryGetTag(6, out var map, out var mapSize) || mapSize < 8)
		{
			Debug.WriteLine("ACPI: Multiboot memory map unavailable");
			return;
		}

		var entrySize = map.Load32();
		if (entrySize < 24 || map.Load32(4) != 0 || (mapSize - 8) % entrySize != 0)
		{
			Debug.WriteLine("ACPI: invalid Multiboot memory map");
			return;
		}

		if (!TryGetRoot(out var rootAddress, out var useXsdt))
		{
			Debug.WriteLine("ACPI: valid Multiboot RSDP not available");
			return;
		}

		var memoryMap = map + 8;
		var entries = (mapSize - 8) / entrySize;
		Debug.WriteLine("ACPI: root physical address: ", new Hex(rootAddress));
		if (!TryReadTable(rootAddress, useXsdt ? XsdtSignature : RsdtSignature, memoryMap, entrySize, entries, out var root))
		{
			Debug.WriteLine("ACPI: invalid or inaccessible root table");
			return;
		}

		var width = useXsdt ? 8 : 4;
		if ((root.Length - HeaderSize) % width != 0)
		{
			Debug.WriteLine("ACPI: invalid root table entries");
			return;
		}

		DiscoverPerformanceTimer(root, width, memoryMap, entrySize, entries);
		DiscoverBootClock(root, width, memoryMap, entrySize, entries);

		for (var offset = (int)HeaderSize; offset < root.Length; offset += width)
		{
			var address = (ulong)Read32(root, offset);
			if (useXsdt)
				address |= (ulong)Read32(root, offset + 4) << 32;

			if (!IsFirmwareRange(address, HeaderSize, memoryMap, entrySize, entries))
			{
				Debug.WriteLine("ACPI: inaccessible root table entry");
				continue;
			}

			if (new Pointer(address).Load32() != MadtSignature)
				continue;

			if (!TryReadTable(address, MadtSignature, memoryMap, entrySize, entries, out var madt))
			{
				Debug.WriteLine("ACPI: invalid or inaccessible MADT");
				return;
			}

			var error = MADTProcessorInventory.Parse(madt, out var inventory);
			if (error != MADTParseError.None)
			{
				Debug.WriteLine("ACPI: MADT processor parse error ", (ulong)error);
				return;
			}

			ProcessorTopology.Initialize(inventory);
			var enabled = 0;
			foreach (var processor in inventory.Processors)
			{
				if (processor.Enabled)
					enabled++;
			}
			ProcessorInformation.SetFirmwareCounts(inventory.Processors.Length, enabled);

			if (ProcessorTopology.HasBootstrapApicId)
				Debug.WriteLine("ACPI: bootstrap processor APIC ID: ", (ulong)ProcessorTopology.BootstrapApicId);
			else
				Debug.WriteLine("ACPI: bootstrap processor APIC ID unavailable or not enabled in MADT");

			Debug.WriteLine("ACPI: discovered processor entries: ", (ulong)ProcessorTopology.Count);
			for (var index = 0; index < ProcessorTopology.Count; index++)
			{
				Debug.Write("ACPI: processor APIC ID: ");
				Debug.Write((ulong)ProcessorTopology.GetApicId(index));
				Debug.Write(" enabled: ");
				Debug.Write(ProcessorTopology.IsEnabled(index) ? 1UL : 0UL);
				Debug.Write(" online-capable: ");
				Debug.Write(ProcessorTopology.IsOnlineCapable(index) ? 1UL : 0UL);
				Debug.Write(" x2APIC: ");
				Debug.Write(ProcessorTopology.IsX2Apic(index) ? 1UL : 0UL);
				Debug.WriteLine();
			}
			return;
		}

		Debug.WriteLine("ACPI: MADT not found");
	}

	private static void DiscoverBootClock(byte[] root, int width, Pointer memoryMap, uint entrySize, uint entries)
	{
		const uint hpetSignature = 0x54455048;
		for (var offset = (int)HeaderSize; offset < root.Length; offset += width)
		{
			var address = (ulong)Read32(root, offset);
			if (width == 8)
				address |= (ulong)Read32(root, offset + 4) << 32;
			if (!IsFirmwareRange(address, HeaderSize, memoryMap, entrySize, entries)
				|| new Pointer(address).Load32() != hpetSignature)
				continue;
			if (!TryReadTable(address, hpetSignature, memoryMap, entrySize, entries, out var table)
				|| table.Length < 56 || table[40] != 0 || Read32(table, 48) != 0)
				break;
			var timerAddress = Read32(table, 44);
			if (timerAddress < 0xFED00000 || timerAddress > 0xFED03000 || (timerAddress & 4095) != 0)
				break;
			BootClock.Initialize(timerAddress);
			return;
		}
		Debug.WriteLine("Boot clock: supported HPET unavailable.");
	}

	private static void DiscoverPerformanceTimer(byte[] root, int width, Pointer memoryMap, uint entrySize, uint entries)
	{
		const uint fadtSignature = 0x50434146;
		for (var offset = (int)HeaderSize; offset < root.Length; offset += width)
		{
			var address = (ulong)Read32(root, offset);
			if (width == 8)
				address |= (ulong)Read32(root, offset + 4) << 32;
			if (!IsFirmwareRange(address, HeaderSize, memoryMap, entrySize, entries) || new Pointer(address).Load32() != fadtSignature)
				continue;
			if (!TryReadTable(address, fadtSignature, memoryMap, entrySize, entries, out var table) || table.Length < 116)
				break;

			var fadt = new FADT(new Pointer(address));
			if (fadt.PMTimerLength == 4 && fadt.PMTimerBlock != 0 && fadt.PMTimerBlock <= ushort.MaxValue - 3)
			{
				FirmwarePerformanceTimer.Configure((ushort)fadt.PMTimerBlock, (fadt.Flags & (1u << 8)) != 0);
				Debug.WriteLine("ACPI: performance timer I/O port: ", new Hex(fadt.PMTimerBlock));
				return;
			}
			break;
		}
		Debug.WriteLine("ACPI: I/O performance timer unavailable");
	}

	private static bool TryGetRoot(out ulong address, out bool useXsdt)
	{
		address = 0;
		useXsdt = false;

		if (Multiboot.V2.TryGetTag(15, out var extended, out var extendedSize) && extendedSize >= 36 &&
			IsRsdpValid(extended, extendedSize, true))
		{
			var xsdt = extended.Load64(24);
			if (xsdt != 0 && xsdt <= uint.MaxValue)
			{
				address = xsdt;
				useXsdt = true;
				return true;
			}

			address = extended.Load32(16);
			if (address != 0)
				return true;
		}

		if (Multiboot.V2.TryGetTag(14, out var legacy, out var legacySize) && legacySize >= 20 &&
			IsRsdpValid(legacy, legacySize, false))
		{
			address = legacy.Load32(16);
			return address != 0;
		}

		return false;
	}

	private static bool IsRsdpValid(Pointer rsdp, uint size, bool extended)
	{
		if (rsdp.Load32() != 0x20445352 || rsdp.Load32(4) != 0x20525450 || !ChecksumValid(rsdp, 20))
			return false;

		if (!extended)
			return true;

		var length = rsdp.Load32(20);
		return rsdp.Load8(15) >= 2 && length >= 36 && length <= size && ChecksumValid(rsdp, length);
	}

	private static bool TryReadTable(ulong address, uint signature, Pointer map, uint entrySize, uint count, out byte[] table)
	{
		table = null;
		if (!IsFirmwareRange(address, HeaderSize, map, entrySize, count))
			return false;

		var source = new Pointer(address);
		var length = source.Load32(4);
		if (source.Load32() != signature || length < HeaderSize || length > MaximumTableSize ||
			!IsFirmwareRange(address, length, map, entrySize, count) || !ChecksumValid(source, length))
			return false;

		table = new byte[length];
		for (var offset = 0u; offset < length; offset++)
			table[offset] = source.Load8(offset);
		return true;
	}

	private static bool IsFirmwareRange(ulong address, uint length, Pointer map, uint entrySize, uint count)
	{
		if (address == 0 || address >= 0x100000000UL || length > 0x100000000UL - address)
			return false;

		for (var index = 0u; index < count; index++)
		{
			var entry = map + index * entrySize;
			var start = entry.Load64();
			var size = entry.Load64(8);
			var type = entry.Load32(16);
			if (type >= 1 && type <= 4 && address >= start && address - start <= size && length <= size - (address - start))
				return true;
		}
		return false;
	}

	private static bool ChecksumValid(Pointer address, uint length)
	{
		var sum = 0u;
		for (var offset = 0u; offset < length; offset++)
			sum += address.Load8(offset);
		return (sum & 0xFF) == 0;
	}

	private static uint Read32(byte[] data, int offset)
	{
		return (uint)data[offset] | ((uint)data[offset + 1] << 8) | ((uint)data[offset + 2] << 16) | ((uint)data[offset + 3] << 24);
	}
}
