// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class SmbiosInventoryTests
{
	[Fact]
	public void ReadsBiosAndSystemStringsWithoutSerialNumbers()
	{
		var table = new List<byte> { 0, 9, 0, 0, 1, 2, 0, 0, 3 };
		table.AddRange(Encoding.ASCII.GetBytes("Vendor\0Version\001/02/2026\0\0"));
		table.AddRange(new byte[] { 1, 8, 1, 0, 1, 2, 3, 4 });
		table.AddRange(Encoding.ASCII.GetBytes("Maker\0Model\0Revision\0PrivateSerial\0\0"));
		table.AddRange(new byte[] { 127, 4, 2, 0, 0, 0 });

		Assert.True(SmbiosInventory.TryParse(table.ToArray(), out var info));
		Assert.Equal("Vendor", info.BiosVendor);
		Assert.Equal("Version", info.BiosVersion);
		Assert.Equal("01/02/2026", info.BiosDate);
		Assert.Equal("Maker", info.Manufacturer);
		Assert.Equal("Model", info.Product);
		Assert.Equal("Revision", info.Version);
	}

	[Theory]
	[InlineData(new byte[] { })]
	[InlineData(new byte[] { 0, 3, 0, 0, 0, 0 })]
	[InlineData(new byte[] { 0, 9, 0, 0, 1, 2, 0, 0, 3, 65, 0 })]
	public void RejectsTruncatedOrMalformedTables(byte[] table)
	{
		Assert.False(SmbiosInventory.TryParse(table, out _));
	}

	[Fact]
	public void ValidatesBothEntryChecksumsAndBoundedTableAddress()
	{
		var entry = new byte[31];
		Encoding.ASCII.GetBytes("_SM_").CopyTo(entry, 0);
		entry[5] = 31;
		Encoding.ASCII.GetBytes("_DMI_").CopyTo(entry, 16);
		entry[22] = 64;
		entry[26] = 15;
		SetChecksum(entry, 16, 15, 21);
		SetChecksum(entry, 0, 31, 4);

		Assert.True(SmbiosInventory.TryGetTableRange(entry, out var address, out var length));
		Assert.Equal(0xF0000u, address);
		Assert.Equal(64u, length);
		entry[21]++;
		SetChecksum(entry, 0, 31, 4);
		Assert.False(SmbiosInventory.TryGetTableRange(entry, out _, out _));
		Assert.False(SmbiosInventory.TryGetTableRange(new byte[30], out _, out _));
	}

	private static void SetChecksum(byte[] entry, int start, int count, int field)
	{
		entry[field] = 0;
		var sum = 0;
		for (var index = start; index < start + count; index++)
			sum += entry[index];
		entry[field] = unchecked((byte)-sum);
	}
}
