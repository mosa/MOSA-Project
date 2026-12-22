// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.ACPI;

public enum MADTParseError
{
	None,
	InvalidHeader,
	InvalidLength,
	InvalidChecksum,
	InvalidEntry,
	DuplicateProcessorId,
	DuplicateLocalApicAddressOverride
}

public readonly struct MADTProcessor
{
	public uint ApicId { get; }

	public uint ProcessorUid { get; }

	public bool IsX2Apic { get; }

	public bool Enabled { get; }

	public bool OnlineCapable { get; }

	public MADTProcessor(uint apicId, bool isX2Apic, uint flags)
		: this(apicId, isX2Apic, flags, 0)
	{
	}

	public MADTProcessor(uint apicId, bool isX2Apic, uint flags, uint processorUid)
	{
		ApicId = apicId;
		ProcessorUid = processorUid;
		IsX2Apic = isX2Apic;
		Enabled = (flags & 1) != 0;
		OnlineCapable = (flags & 2) != 0;
	}
}

/// <summary>
/// A validated MADT processor inventory. Discovery does not imply that a processor is online.
/// </summary>
public sealed class MADTProcessorInventory
{
	private const int HeaderSize = 44;
	private const uint Signature = 0x43495041;

	public ulong LocalApicAddress { get; }

	public MADTProcessor[] Processors { get; }

	private MADTProcessorInventory(ulong localApicAddress, MADTProcessor[] processors)
	{
		LocalApicAddress = localApicAddress;
		Processors = processors;
	}

	/// <summary>
	/// Parses a complete copy of an ACPI MADT. On failure, no partial inventory is returned.
	/// </summary>
	public static MADTParseError Parse(byte[] table, out MADTProcessorInventory inventory)
	{
		inventory = null;

		if (table == null || table.Length < HeaderSize || Read32(table, 0) != Signature)
			return MADTParseError.InvalidHeader;

		var length = Read32(table, 4);
		if (length < HeaderSize || length != (uint)table.Length)
			return MADTParseError.InvalidLength;

		var checksum = 0;
		for (var index = 0; index < table.Length; index++)
			checksum = (checksum + table[index]) & 0xFF;

		if (checksum != 0)
			return MADTParseError.InvalidChecksum;

		var processors = new MADTProcessor[(table.Length - HeaderSize) / 8];
		var count = 0;
		var localApicAddress = (ulong)Read32(table, 36);
		var hasAddressOverride = false;

		for (var offset = HeaderSize; offset < table.Length;)
		{
			if (table.Length - offset < 2)
				return MADTParseError.InvalidEntry;

			var type = table[offset];
			var size = table[offset + 1];
			if (size < 2 || size > table.Length - offset)
				return MADTParseError.InvalidEntry;

			if (type == 0 || type == 9)
			{
				var isX2Apic = type == 9;
				if (size < (isX2Apic ? 16 : 8))
					return MADTParseError.InvalidEntry;

				var id = isX2Apic ? Read32(table, offset + 4) : table[offset + 3];
				var uid = isX2Apic ? Read32(table, offset + 12) : table[offset + 2];
				var flags = Read32(table, offset + (isX2Apic ? 8 : 4));
				for (var index = 0; index < count; index++)
				{
					if ((flags & 3) != 0 && (processors[index].Enabled || processors[index].OnlineCapable) && processors[index].ApicId == id)
						return MADTParseError.DuplicateProcessorId;
				}

				processors[count++] = new MADTProcessor(id, isX2Apic, flags, uid);
			}
			else if (type == 5)
			{
				if (size < 12)
					return MADTParseError.InvalidEntry;
				if (hasAddressOverride)
					return MADTParseError.DuplicateLocalApicAddressOverride;

				localApicAddress = Read32(table, offset + 4) | ((ulong)Read32(table, offset + 8) << 32);
				hasAddressOverride = true;
			}

			offset += size;
		}

		var result = new MADTProcessor[count];
		for (var index = 0; index < count; index++)
			result[index] = processors[index];

		inventory = new MADTProcessorInventory(localApicAddress, result);
		return MADTParseError.None;
	}

	private static uint Read32(byte[] data, int offset)
	{
		return (uint)data[offset] | ((uint)data[offset + 1] << 8) | ((uint)data[offset + 2] << 16) | ((uint)data[offset + 3] << 24);
	}
}
