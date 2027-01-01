// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class MADTProcessorInventoryTests
{
	[Fact]
	public void ParsesProcessorsAndAddressOverride()
	{
		var table = BuildTable(
			[0, 8, 0x55, 7, 1, 0, 0, 0],
			[9, 16, 0, 0, 0x34, 0x12, 0, 0, 2, 0, 0, 0, 0x78, 0x56, 0x34, 0x12],
			[5, 12, 0, 0, 0, 0, 0xE0, 0xFE, 1, 0, 0, 0]);

		Assert.Equal(MADTParseError.None, MADTProcessorInventory.Parse(table, out var inventory));
		Assert.Equal(0x1FEE00000UL, inventory.LocalApicAddress);
		Assert.Equal(2, inventory.Processors.Length);
		Assert.Equal(7u, inventory.Processors[0].ApicId);
		Assert.Equal(0x55u, inventory.Processors[0].ProcessorUid);
		Assert.True(inventory.Processors[0].Enabled);
		Assert.False(inventory.Processors[0].IsX2Apic);
		Assert.Equal(0x1234u, inventory.Processors[1].ApicId);
		Assert.Equal(0x12345678u, inventory.Processors[1].ProcessorUid);
		Assert.True(inventory.Processors[1].IsX2Apic);
		Assert.True(inventory.Processors[1].OnlineCapable);
		Assert.False(inventory.Processors[1].Enabled);
		Assert.Empty(inventory.IoApics);
		Assert.Empty(inventory.InterruptOverrides);
	}

	[Fact]
	public void ParsesIoApicsAndIsaInterruptOverrides()
	{
		var table = BuildTable(
			[1, 12, 2, 0, 0, 0, 0xC0, 0xFE, 0, 0, 0, 0],
			[1, 12, 3, 0, 0, 0x10, 0xC0, 0xFE, 24, 0, 0, 0],
			[2, 10, 0, 0, 2, 0, 0, 0, 0, 0],
			[2, 10, 0, 9, 20, 0, 0, 0, 15, 0]);

		Assert.Equal(MADTParseError.None, MADTProcessorInventory.Parse(table, out var inventory));
		Assert.Equal(2, inventory.IoApics.Length);
		Assert.Equal((byte)2, inventory.IoApics[0].Id);
		Assert.Equal(0xFEC00000u, inventory.IoApics[0].Address);
		Assert.Equal(0u, inventory.IoApics[0].GlobalSystemInterruptBase);
		Assert.Equal((byte)3, inventory.IoApics[1].Id);
		Assert.Equal(0xFEC01000u, inventory.IoApics[1].Address);
		Assert.Equal(24u, inventory.IoApics[1].GlobalSystemInterruptBase);
		Assert.Equal(2, inventory.InterruptOverrides.Length);
		Assert.Equal((byte)0, inventory.InterruptOverrides[0].Source);
		Assert.Equal(2u, inventory.InterruptOverrides[0].GlobalSystemInterrupt);
		Assert.False(inventory.InterruptOverrides[0].ActiveLow);
		Assert.False(inventory.InterruptOverrides[0].LevelTriggered);
		Assert.Equal((byte)9, inventory.InterruptOverrides[1].Source);
		Assert.Equal(20u, inventory.InterruptOverrides[1].GlobalSystemInterrupt);
		Assert.True(inventory.InterruptOverrides[1].ActiveLow);
		Assert.True(inventory.InterruptOverrides[1].LevelTriggered);
	}

	[Fact]
	public void RejectsBadHeaderLengthAndChecksumWithoutReturningInventory()
	{
		Assert.Equal(MADTParseError.InvalidHeader, MADTProcessorInventory.Parse(null, out var missing));
		Assert.Null(missing);
		var invalidLength = BuildTable();
		invalidLength[4]++;
		Assert.Equal(MADTParseError.InvalidLength, MADTProcessorInventory.Parse(invalidLength, out var lengthResult));
		Assert.Null(lengthResult);
		var invalidChecksum = BuildTable();
		invalidChecksum[10]++;
		Assert.Equal(MADTParseError.InvalidChecksum, MADTProcessorInventory.Parse(invalidChecksum, out var checksumResult));
		Assert.Null(checksumResult);
	}

	[Theory]
	[MemberData(nameof(InvalidEntries))]
	public void RejectsMalformedOrAmbiguousEntries(byte[][] entries, MADTParseError expected)
	{
		Assert.Equal(expected, MADTProcessorInventory.Parse(BuildTable(entries), out var inventory));
		Assert.Null(inventory);
	}

	public static IEnumerable<object[]> InvalidEntries()
	{
		yield return [new byte[][] { [0, 1] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [0, 8, 0, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [9, 8, 0, 0, 0, 0, 0, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [1, 8, 0, 0, 0, 0, 0, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [1, 12, 1, 0, 1, 0, 0xC0, 0xFE, 0, 0, 0, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [2, 8, 0, 0, 0, 0, 0, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [2, 10, 1, 0, 0, 0, 0, 0, 0, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [2, 10, 0, 16, 0, 0, 0, 0, 0, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [2, 10, 0, 0, 0, 0, 0, 0, 2, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [2, 10, 0, 0, 0, 0, 0, 0, 8, 0] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [2, 10, 0, 0, 0, 0, 0, 0, 0, 1] }, MADTParseError.InvalidEntry];
		yield return [new byte[][] { [1, 12, 1, 0, 0, 0, 0xC0, 0xFE, 0, 0, 0, 0], [1, 12, 1, 0, 0, 0x10, 0xC0, 0xFE, 24, 0, 0, 0] }, MADTParseError.DuplicateIoApic];
		yield return [new byte[][] { [2, 10, 0, 0, 2, 0, 0, 0, 0, 0], [2, 10, 0, 0, 3, 0, 0, 0, 0, 0] }, MADTParseError.DuplicateInterruptOverride];
		yield return [new byte[][] { [2, 10, 0, 0, 2, 0, 0, 0, 0, 0], [2, 10, 0, 1, 2, 0, 0, 0, 0, 0] }, MADTParseError.DuplicateInterruptOverride];
		yield return [new byte[][] { [0, 8, 0, 7, 1, 0, 0, 0], [0, 8, 1, 7, 1, 0, 0, 0] }, MADTParseError.DuplicateProcessorId];
		yield return [new byte[][] { [5, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [5, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] }, MADTParseError.DuplicateLocalApicAddressOverride];
	}

	private static byte[] BuildTable(params byte[][] entries)
	{
		var table = new byte[44 + entries.Sum(entry => entry.Length)];
		BitConverter.GetBytes(0x43495041u).CopyTo(table, 0);
		BitConverter.GetBytes((uint)table.Length).CopyTo(table, 4);
		BitConverter.GetBytes(0xFEE00000u).CopyTo(table, 36);
		var offset = 44;
		foreach (var entry in entries)
		{
			entry.CopyTo(table, offset);
			offset += entry.Length;
		}
		table[9] = unchecked((byte)-table.Sum(value => value));
		return table;
	}
}
