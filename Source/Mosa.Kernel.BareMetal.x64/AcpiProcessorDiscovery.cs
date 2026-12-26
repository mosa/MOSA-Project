// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

internal static class AcpiProcessorDiscovery
{
	private const uint MaximumTableSize = 0x100000;
	private const uint HeaderSize = 36;
	private const uint RsdtSignature = 0x54445352;
	private const uint XsdtSignature = 0x54445358;
	private const uint MadtSignature = 0x43495041;

	internal static MADTProcessorInventory Inventory { get; private set; }

	internal static void Discover()
	{
		Inventory = null;
		if (!TryGetRoot(out var rootAddress, out var useXsdt) ||
			!TryReadTable(rootAddress, useXsdt ? XsdtSignature : RsdtSignature, out var root))
		{
			Debug.WriteLineM1("W", "smp", "x64_acpi.root_unavailable");
			return;
		}

		var width = useXsdt ? 8 : 4;
		if ((root.Length - HeaderSize) % width != 0)
		{
			Debug.WriteLineM1("E", "smp", "x64_acpi.root_entries_invalid");
			return;
		}

		DiscoverPerformanceTimer(root, width);

		for (var offset = (int)HeaderSize; offset < root.Length; offset += width)
		{
			var address = (ulong)Read32(root, offset);
			if (useXsdt)
				address |= (ulong)Read32(root, offset + 4) << 32;
			if (!LimineBoot.TryGetFirmwareRange(address, HeaderSize, out var header) || header.Load32() != MadtSignature)
				continue;

			if (!TryReadTable(address, MadtSignature, out var madt))
			{
				Debug.WriteLineM1("E", "smp", "x64_acpi.madt_invalid");
				return;
			}
			var error = MADTProcessorInventory.Parse(madt, out var inventory);
			if (error != MADTParseError.None)
			{
				Debug.WriteLineM1("E", "smp", "x64_acpi.madt_parse_failed", "error", (ulong)error);
				return;
			}

			if (!LocalAPIC.TryInspectBootstrap(out var apicAddress, out _) || inventory.LocalApicAddress != apicAddress)
			{
				Debug.WriteLineM1("E", "smp", "x64_acpi.apic_mismatch");
				return;
			}
			var bootstrapId = (uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF;
			var enabled = 0;
			var bootstrapFound = false;
			foreach (var processor in inventory.Processors)
			{
				if (!processor.Enabled)
					continue;
				enabled++;
				bootstrapFound |= processor.ApicId == bootstrapId;
			}
			if (!bootstrapFound)
			{
				Debug.WriteLineM1("E", "smp", "x64_acpi.bsp_missing");
				return;
			}

			Inventory = inventory;
			ProcessorInformation.SetFirmwareCounts(inventory.Processors.Length, enabled);
			Debug.WriteLineM1("I", "smp", "x64_acpi.processors.enabled", "count", (ulong)enabled);
			return;
		}
		Debug.WriteLineM1("W", "smp", "x64_acpi.madt_unavailable");
	}

	private static void DiscoverPerformanceTimer(byte[] root, int width)
	{
		const uint fadtSignature = 0x50434146;
		for (var offset = (int)HeaderSize; offset < root.Length; offset += width)
		{
			var address = (ulong)Read32(root, offset);
			if (width == 8)
				address |= (ulong)Read32(root, offset + 4) << 32;
			if (!LimineBoot.TryGetFirmwareRange(address, HeaderSize, out var header) || header.Load32() != fadtSignature)
				continue;
			if (!TryReadTable(address, fadtSignature, out var table) || table.Length < 116 ||
				!LimineBoot.TryGetFirmwareRange(address, 116, out var fadtPointer))
				break;

			var fadt = new FADT(fadtPointer);
			if (fadt.PMTimerLength == 4 && fadt.PMTimerBlock != 0 && fadt.PMTimerBlock <= ushort.MaxValue - 3)
			{
				FirmwarePerformanceTimer.Configure((ushort)fadt.PMTimerBlock, (fadt.Flags & (1u << 8)) != 0);
				Debug.WriteLineM1("I", "clock", "x64_acpi.io_timer.ready", "port", fadt.PMTimerBlock);
				return;
			}
			break;
		}
		Debug.WriteLineM1("W", "clock", "x64_acpi.io_timer_unavailable");
	}

	internal static bool TryFindTable(uint signature, out byte[] table)
	{
		table = null;
		if (!TryGetRoot(out var rootAddress, out var useXsdt) ||
			!TryReadTable(rootAddress, useXsdt ? XsdtSignature : RsdtSignature, out var root))
			return false;

		var width = useXsdt ? 8 : 4;
		if ((root.Length - HeaderSize) % width != 0)
			return false;

		for (var offset = (int)HeaderSize; offset < root.Length; offset += width)
		{
			var address = (ulong)Read32(root, offset);
			if (useXsdt)
				address |= (ulong)Read32(root, offset + 4) << 32;

			if (LimineBoot.TryGetFirmwareRange(address, HeaderSize, out var header) && header.Load32() == signature)
				return TryReadTable(address, signature, out table);
		}

		return false;
	}

	private static bool TryGetRoot(out ulong address, out bool useXsdt)
	{
		address = 0;
		useXsdt = false;
		if (!LimineBoot.TryGetRsdpAddress(out var physical))
		{
			Debug.WriteLineM1("W", "smp", "x64_acpi.rsdp_response_unavailable");
			return false;
		}

		if (!LimineBoot.TryGetFirmwareRange(physical, 20, out var rsdp))
		{
			Debug.WriteLineM1Hex("W", "smp", "x64_acpi.rsdp_range_unavailable", "address", physical);
			return false;
		}

		if (rsdp.Load32() != 0x20445352 || rsdp.Load32(4) != 0x20525450 || !ChecksumValid(rsdp, 20))
		{
			Debug.WriteLineM1Hex("W", "smp", "x64_acpi.rsdp_invalid", "address", physical);
			return false;
		}

		Debug.WriteLineM1Address("D", "smp", "x64_acpi.rsdp_found", "address", physical, "revision", rsdp.Load8(15));
		if (rsdp.Load8(15) >= 2)
		{
			if (!LimineBoot.TryGetFirmwareRange(physical, 36, out rsdp))
				return false;
			var length = rsdp.Load32(20);
			if (length < 36 || length > MaximumTableSize ||
				!LimineBoot.TryGetFirmwareRange(physical, length, out rsdp) || !ChecksumValid(rsdp, length))
				return false;
			address = rsdp.Load64(24);
			if (address != 0)
			{
				useXsdt = true;
				return true;
			}
		}
		address = rsdp.Load32(16);
		return address != 0;
	}

	internal static bool TryReadTable(ulong address, uint signature, out byte[] table)
	{
		table = null;
		if (!LimineBoot.TryGetFirmwareRange(address, HeaderSize, out var source))
		{
			Debug.WriteLineM1Hex("W", "smp", "x64_acpi.table_range_unavailable", "address", address);
			return false;
		}

		var length = source.Load32(4);
		if (source.Load32() != signature || length < HeaderSize || length > MaximumTableSize ||
			!LimineBoot.TryGetFirmwareRange(address, length, out source) || !ChecksumValid(source, length))
		{
			Debug.WriteLineM1Address("W", "smp", "x64_acpi.table_invalid", "address", address, "length", length);
			return false;
		}

		table = new byte[length];
		for (var offset = 0u; offset < length; offset++)
			table[offset] = source.Load8(offset);
		return true;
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
