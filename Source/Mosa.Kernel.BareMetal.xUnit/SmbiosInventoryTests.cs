// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class SmbiosInventoryTests
{
	[Theory]
	[InlineData(9, 1, true, 8u)]
	[InlineData(12, 4, true, 8u)]
	[InlineData(7, 1, false, 8u)]
	[InlineData(12, 5, false, 8u)]
	[InlineData(1048584, 1048577, false, 8u)]
	public void ValidatesMultibootSmbiosTagTableRange(uint tagDataSize, uint tableLength, bool expectedValid, uint expectedOffset)
	{
		Assert.Equal(expectedValid, SmbiosInventory.TryGetMultibootTableRange(tagDataSize, tableLength, out var offset));
		Assert.Equal(expectedOffset, offset);
	}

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
	[InlineData(false, "unavailable", "unavailable", "unavailable", "unavailable")]
	[InlineData(true, "SystemSerial", "BoardSerial", "ProcessorSerial", "MemorySerial")]
	public void SerialNumbersRequireExplicitOptIn(bool includeSerialNumbers, string system, string board, string processor, string memory)
	{
		var table = new List<byte> { 0, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		table.AddRange(new byte[] { 1, 8, 0, 0, 0, 0, 0, 1 });
		table.AddRange(Encoding.ASCII.GetBytes("SystemSerial\0\0"));
		table.AddRange(new byte[] { 2, 8, 0, 0, 0, 0, 0, 1 });
		table.AddRange(Encoding.ASCII.GetBytes("BoardSerial\0\0"));
		var cpu = new byte[33];
		cpu[0] = 4;
		cpu[1] = 33;
		cpu[7] = 2;
		cpu[16] = 3;
		cpu[32] = 1;
		table.AddRange(cpu);
		table.AddRange(Encoding.ASCII.GetBytes("ProcessorSerial\0ProcessorMaker\0ProcessorModel\0\0"));
		var dimm = new byte[27];
		dimm[0] = 17;
		dimm[1] = 27;
		dimm[23] = 2;
		dimm[24] = 1;
		dimm[26] = 3;
		table.AddRange(dimm);
		table.AddRange(Encoding.ASCII.GetBytes("MemorySerial\0MemoryMaker\0MemoryPart\0\0"));
		table.AddRange(new byte[] { 127, 4, 0, 0, 0, 0 });

		Assert.True(SmbiosInventory.TryParse(table.ToArray(), out var info, includeSerialNumbers));
		Assert.Equal(system, info.SerialNumber);
		Assert.Equal(board, info.BoardSerialNumber);
		var cpuInfo = Assert.Single(info.Processors);
		Assert.Equal("ProcessorMaker", cpuInfo.Manufacturer);
		Assert.Equal("ProcessorModel", cpuInfo.Model);
		Assert.Equal(processor, cpuInfo.SerialNumber);
		var memoryInfo = Assert.Single(info.MemoryDevices);
		Assert.Equal("MemoryMaker", memoryInfo.Manufacturer);
		Assert.Equal("MemoryPart", memoryInfo.PartNumber);
		Assert.Equal(memory, memoryInfo.SerialNumber);
	}

	[Fact]
	public void OptionalSerialFieldsMissingFromOlderStructuresAreUnavailable()
	{
		Assert.True(SmbiosInventory.TryParse(CreateHardwareTable(4096, 27), out var info, true));
		Assert.Equal("unavailable", info.SerialNumber);
		Assert.Equal("PrivateSerial", info.BoardSerialNumber);
		Assert.Equal("unavailable", Assert.Single(info.Processors).SerialNumber);
		Assert.Equal("PrivateSerial", Assert.Single(info.MemoryDevices).SerialNumber);
	}

	[Fact]
	public void ShortStructuresAndMissingSerialStringsAreUnavailable()
	{
		var table = new List<byte> { 0, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		table.AddRange(new byte[] { 1, 8, 0, 0, 0, 0, 0, 2, (byte)'X', 0, 0 });
		table.AddRange(new byte[] { 2, 7, 0, 0, 0, 0, 0, 0, 0 });
		var cpu = new byte[32];
		cpu[0] = 4;
		cpu[1] = 32;
		table.AddRange(cpu);
		table.AddRange(new byte[] { 0, 0 });
		var dimm = new byte[24];
		dimm[0] = 17;
		dimm[1] = 24;
		table.AddRange(dimm);
		table.AddRange(new byte[] { 0, 0, 127, 4, 0, 0, 0, 0 });

		Assert.True(SmbiosInventory.TryParse(table.ToArray(), out var info, true));
		Assert.Equal("unavailable", info.SerialNumber);
		Assert.Equal("unavailable", info.BoardSerialNumber);
		Assert.Equal("unavailable", Assert.Single(info.Processors).SerialNumber);
		Assert.Equal("unavailable", Assert.Single(info.MemoryDevices).SerialNumber);
	}

	[Fact]
	public void ReadsChassisAndExtendedProcessorTopology()
	{
		var table = new List<byte> { 0, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		table.AddRange(new byte[] { 3, 7, 0, 0, 1, 0x84, 2 });
		table.AddRange(Encoding.ASCII.GetBytes("ChassisMaker\0ChassisRevision\0\0"));
		var cpu = new byte[48];
		cpu[0] = 4;
		cpu[1] = 48;
		cpu[4] = 1;
		cpu[6] = 0xFE;
		cpu[35] = 0xFF;
		cpu[36] = 0xFF;
		cpu[37] = 0xFF;
		cpu[40] = 0x34;
		cpu[41] = 0x12;
		cpu[42] = 0x2C;
		cpu[43] = 1;
		cpu[44] = 2;
		cpu[46] = 4;
		table.AddRange(cpu);
		table.AddRange(Encoding.ASCII.GetBytes("Socket 0\0\0"));
		table.AddRange(new byte[] { 127, 4, 0, 0, 0, 0 });

		Assert.True(SmbiosInventory.TryParse(table.ToArray(), out var info));
		Assert.True(info.HasChassis);
		Assert.Equal("ChassisMaker", info.ChassisManufacturer);
		Assert.Equal("ChassisRevision", info.ChassisVersion);
		Assert.Equal((byte)4, info.ChassisType);
		var processor = Assert.Single(info.Processors);
		Assert.Equal("Socket 0", processor.Socket);
		Assert.Equal(0x1234u, processor.Family);
		Assert.Equal(300u, processor.CoreCount);
		Assert.Equal(2u, processor.EnabledCoreCount);
		Assert.Equal(4u, processor.ThreadCount);
	}

	[Fact]
	public void MissingExtendedProcessorFieldsRemainUnknown()
	{
		var table = new List<byte> { 0, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		var cpu = new byte[38];
		cpu[0] = 4;
		cpu[1] = 38;
		cpu[6] = 0xFE;
		cpu[35] = 0xFF;
		cpu[36] = 0xFF;
		cpu[37] = 0xFF;
		table.AddRange(cpu);
		table.AddRange(new byte[] { 0, 0, 127, 4, 0, 0, 0, 0 });

		Assert.True(SmbiosInventory.TryParse(table.ToArray(), out var info));
		Assert.False(info.HasChassis);
		var processor = Assert.Single(info.Processors);
		Assert.Equal(0u, processor.Family);
		Assert.Equal(0u, processor.CoreCount);
		Assert.Equal(0u, processor.EnabledCoreCount);
		Assert.Equal(0u, processor.ThreadCount);
	}

	[Fact]
	public void ReadsLegacyProcessorFamilyAndCounts()
	{
		var table = new List<byte> { 0, 9, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		var cpu = new byte[38];
		cpu[0] = 4;
		cpu[1] = 38;
		cpu[6] = 0xB3;
		cpu[35] = 4;
		cpu[36] = 3;
		cpu[37] = 8;
		table.AddRange(cpu);
		table.AddRange(new byte[] { 0, 0, 127, 4, 0, 0, 0, 0 });

		Assert.True(SmbiosInventory.TryParse(table.ToArray(), out var info));
		var processor = Assert.Single(info.Processors);
		Assert.Equal(0xB3u, processor.Family);
		Assert.Equal(4u, processor.CoreCount);
		Assert.Equal(3u, processor.EnabledCoreCount);
		Assert.Equal(8u, processor.ThreadCount);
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
