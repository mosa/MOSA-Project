// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.DeviceDriver.ACPI;

/// <summary>
/// Describes a long local APIC entry in the ACPI MADT.
/// </summary>
public readonly struct LongLocalAPICEntry
{
	public readonly Pointer Pointer;

	public const uint Size = Offset.Size;

	private static class Offset
	{
		public const int Entry = 0;
		public const int Reserved = Entry + MADTEntry.Offset.Size;
		public const int ApicAddress = Reserved + 2;
		public const int Size = ApicAddress + 8;
	}

	public LongLocalAPICEntry(Pointer entry) => Pointer = entry;

	public MADTEntry MADTEntry => new MADTEntry(Pointer + Offset.Entry);

	public byte Reserved => Pointer.Load8(Offset.Reserved);

	public ulong ApicAddress => Pointer.Load64(Offset.ApicAddress);
}
