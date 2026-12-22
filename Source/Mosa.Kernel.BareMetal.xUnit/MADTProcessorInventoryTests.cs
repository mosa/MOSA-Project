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
