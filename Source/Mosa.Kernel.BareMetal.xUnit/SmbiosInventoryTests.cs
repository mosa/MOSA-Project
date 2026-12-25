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

	[Fact]
	public void ReadsBoardProcessorAndMemoryWithoutUniqueIdentifiers()
	{
		var table = CreateHardwareTable(4096, 32);

		Assert.True(SmbiosInventory.TryParse(table, out var info));
		Assert.Equal("BoardMaker", info.BoardManufacturer);
		Assert.Equal("BoardModel", info.BoardProduct);
		Assert.Equal("Revision", info.BoardVersion);
		var processor = Assert.Single(info.Processors);
		Assert.Equal("CPU Model", processor.Model);
		Assert.Equal(3200u, processor.MaximumMHz);
		Assert.Equal(3000u, processor.CurrentMHz);
		var memory = Assert.Single(info.MemoryDevices);
		Assert.Equal("DIMM1", memory.Locator);
		Assert.Equal("MemoryMaker", memory.Manufacturer);
		Assert.True(memory.SizeKnown);
		Assert.Equal(4096UL * 1024, memory.SizeKiB);
		Assert.Equal(1600u, memory.Speed);
		Assert.Equal((byte)24, memory.Type);
		Assert.Equal((byte)9, memory.FormFactor);
	}

	[Theory]
	[InlineData(0, 32, true, 0UL)]
	[InlineData(0xFFFF, 32, false, 0UL)]
	[InlineData(0x8001, 32, true, 1UL)]
	[InlineData(0x7FFF, 32, true, 65536UL * 1024)]
	[InlineData(0x7FFF, 27, false, 0UL)]
	public void HandlesEmptyUnknownKilobyteAndExtendedMemorySizes(int size, int length, bool known, ulong sizeKiB)
	{
		Assert.True(SmbiosInventory.TryParse(CreateHardwareTable(size, length), out var info));
		var memory = Assert.Single(info.MemoryDevices);
		Assert.Equal(known, memory.SizeKnown);
		Assert.Equal(sizeKiB, memory.SizeKiB);
	}

	private static byte[] CreateHardwareTable(int size, int memoryLength)
	{
		var table = new List<byte> { 0, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		var board = new byte[9];
		board[0] = 2;
		board[1] = 9;
		board[4] = 1;
		board[5] = 2;
		board[6] = 3;
		board[7] = 4;
		board[8] = 5;
		table.AddRange(board);
		table.AddRange(Encoding.ASCII.GetBytes("BoardMaker\0BoardModel\0Revision\0PrivateSerial\0PrivateAssetTag\0\0"));
		var processor = new byte[26];
		processor[0] = 4;
		processor[1] = 26;
		processor[16] = 1;
		processor[20] = 128;
		processor[21] = 12;
		processor[22] = 184;
		processor[23] = 11;
		table.AddRange(processor);
		table.AddRange(Encoding.ASCII.GetBytes("CPU Model\0\0"));
		var memory = new byte[memoryLength];
		memory[0] = 17;
		memory[1] = (byte)memoryLength;
		memory[12] = (byte)size;
		memory[13] = (byte)(size >> 8);
		memory[14] = 9;
		memory[16] = 1;
		memory[18] = 24;
		memory[21] = 64;
		memory[22] = 6;
		memory[23] = 2;
		memory[24] = 3;
		memory[25] = 4;
		if (memoryLength >= 32)
			memory[30] = 1;

		table.AddRange(memory);
		table.AddRange(Encoding.ASCII.GetBytes("DIMM1\0MemoryMaker\0PrivateSerial\0PrivateAssetTag\0\0"));
		table.AddRange(new byte[] { 127, 4, 0, 0, 0, 0 });
		return table.ToArray();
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
