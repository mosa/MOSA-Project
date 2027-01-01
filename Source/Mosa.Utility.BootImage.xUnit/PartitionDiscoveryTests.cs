// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class PartitionDiscoveryTests
{
	[Fact]
	public void DiscoversGeneratedGptOnLargeDisk()
	{
		var disk = CreateGpt((1UL << 32) + 8192);
		var partition = Assert.Single(PartitionTable.Read(disk));
		Assert.Equal(2048UL, partition.StartLBA);
		Assert.Equal(disk.TotalBlocks - 2081, partition.TotalBlocks);
		Assert.True(partition.EndLBA > uint.MaxValue);
	}

	[Fact]
	public void DiscoversGptPartitionBeginningAbove32BitsAndReadOnlyFlag()
	{
		var disk = CreateGpt((1UL << 32) + 8192);
		var entries = disk.ReadBlock(2, 32);
		Write64(entries, 32, (1UL << 32) + 10);
		Write64(entries, 48, 1UL << 60);
		UpdateEntries(disk, entries);
		var partition = Assert.Single(PartitionTable.Read(disk));
		Assert.Equal((1UL << 32) + 10, partition.StartLBA);
		Assert.True(partition.ReadOnly);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	public void RejectsCorruptOrUnboundedGptWithoutExposingProtectiveMbr(int corruption)
	{
		var disk = CreateGpt(8192);
		var header = disk.ReadBlock(1, 1);
		var entries = disk.ReadBlock(2, 32);
		switch (corruption)
		{
			case 0: header[16] ^= 1; break;
			case 1: entries[40] ^= 1; disk.WriteBlock(2, 32, entries); break;
			case 2: Write32(header, 80, uint.MaxValue); FixHeader(header); break;
			case 3: Write64(header, 72, ulong.MaxValue); FixHeader(header); break;
			case 4: Write64(entries, 40, disk.TotalBlocks); UpdateEntries(disk, entries); Assert.Empty(PartitionTable.Read(disk)); return;
			case 5: Write64(header, 40, ulong.MaxValue); FixHeader(header); break;
			case 6: Write32(header, 84, 0x80000000); FixHeader(header); break;
		}
		disk.WriteBlock(1, 1, header);
		Assert.Empty(PartitionTable.Read(disk));
	}

	[Fact]
	public void RejectsOverlappingPartitionsAndFailedReads()
	{
		var disk = CreateGpt(8192);
		var entries = disk.ReadBlock(2, 32);
		Array.Copy(entries, 0, entries, 128, 128);
		UpdateEntries(disk, entries);
		Assert.Empty(PartitionTable.Read(disk));
		disk.FailReadLba = 1;
		Assert.Empty(PartitionTable.Read(disk));
	}

	[Fact]
	public void DoesNotFallBackToHybridMbrWhenGptIsInvalid()
	{
		var disk = CreateGpt(8192);
		var mbr = new MasterBootBlock(disk);
		mbr.Partitions[1].PartitionType = PartitionType.FAT16;
		mbr.Partitions[1].StartLBA = 100;
		mbr.Partitions[1].TotalBlocks = 1000;
		Assert.True(mbr.Write());
		disk.FailReadLba = 3;
		Assert.Empty(PartitionTable.Read(disk));
	}

	[Fact]
	public void PreservesValidMbrAndRejectsOutOfRangeEntries()
	{
		var disk = new SparseDisk(8192);
		var mbr = new MasterBootBlock(disk);
		mbr.Partitions[0].PartitionType = PartitionType.FAT16;
		mbr.Partitions[0].StartLBA = 100;
		mbr.Partitions[0].TotalBlocks = 1000;
		mbr.Partitions[1].PartitionType = PartitionType.FAT32;
		mbr.Partitions[1].StartLBA = 8000;
		mbr.Partitions[1].TotalBlocks = 500;
		Assert.True(mbr.Write());
		var partition = Assert.Single(PartitionTable.Read(disk));
		Assert.Equal(100UL, partition.StartLBA);
		Assert.Equal(1000UL, partition.TotalBlocks);
	}

	[Fact]
	public void PartitionDriverTranslatesLargeOffsetsAndEnforcesBounds()
	{
		var disk = new SparseDisk((1UL << 32) + 1000);
		var device = new Device { Parent = new Device { DeviceDriver = disk, Name = "disk" }, Configuration = new DiskPartitionConfiguration { StartLBA = 1UL << 32, TotalBlocks = 900 } };
		var driver = new PartitionDeviceDriver();
		driver.Setup(device);
		driver.Initialize();
		var data = new byte[512];
		data[0] = 123;
		Assert.True(driver.WriteBlock(899, 1, data));
		Assert.Equal(123, disk.ReadBlock((1UL << 32) + 899, 1)[0]);
		Assert.False(driver.ReadBlock(900, 1, data));
		Assert.False(driver.WriteBlock(ulong.MaxValue, 1, data));
		Assert.Throws<InvalidOperationException>(() => driver.ReadBlock(900, 1));
		var invalid = new PartitionDeviceDriver();
		var badDevice = new Device { Parent = device.Parent, Configuration = new DiskPartitionConfiguration { StartLBA = disk.TotalBlocks - 1, TotalBlocks = 2 } };
		invalid.Setup(badDevice);
		invalid.Initialize();
		Assert.Equal(DeviceStatus.Error, badDevice.Status);
	}

	[Fact]
	public void PartitionDriverSupportsLargeRelativeAddressesAndReadOnly()
	{
		var disk = new SparseDisk((1UL << 33) + 100);
		var config = new DiskPartitionConfiguration { StartLBA = 1UL << 32, TotalBlocks = (1UL << 32) + 50 };
		var device = new Device { Parent = new Device { DeviceDriver = disk }, Configuration = config };
		var driver = new PartitionDeviceDriver();
		driver.Setup(device);
		driver.Initialize();
		var data = new byte[512];
		data[0] = 45;
		Assert.True(driver.WriteBlock((1UL << 32) + 10, 1, data));
		Assert.Equal(45, disk.ReadBlock((1UL << 33) + 10, 1)[0]);
		config.ReadOnly = true;
		var readOnly = new PartitionDeviceDriver();
		readOnly.Setup(device);
		readOnly.Initialize();
		Assert.False(readOnly.CanWrite);
		Assert.False(readOnly.WriteBlock(0, 1, data));
	}

	private static SparseDisk CreateGpt(ulong blocks)
	{
		var disk = new SparseDisk(blocks);
		new GuidPartitionTable(disk).Write();
		var mbr = new MasterBootBlock(disk);
		mbr.Partitions[0].PartitionType = PartitionType.GPT;
		mbr.Partitions[0].StartLBA = 1;
		mbr.Partitions[0].TotalBlocks = Math.Min(blocks - 1, uint.MaxValue);
		Assert.True(mbr.Write());
		return disk;
	}

	private static void UpdateEntries(SparseDisk disk, byte[] entries)
	{
		Assert.True(disk.WriteBlock(2, 32, entries));
		var header = disk.ReadBlock(1, 1);
		Write32(header, 88, Crc(entries, entries.Length));
		FixHeader(header);
		Assert.True(disk.WriteBlock(1, 1, header));
	}

	private static void FixHeader(byte[] header)
	{
		Write32(header, 16, 0);
		Write32(header, 16, Crc(header, 92));
	}

	private static uint Crc(byte[] bytes, int length)
	{
		var crc = uint.MaxValue;
		for (var i = 0; i < length; i++)
		{
			crc ^= bytes[i];
			for (var b = 0; b < 8; b++)
				crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320U : 0U);
		}
		return ~crc;
	}

	private static void Write32(byte[] bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);
	private static void Write64(byte[] bytes, int offset, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset), value);

	private sealed class SparseDisk(ulong blocks) : BaseDeviceDriver, IDiskDevice
	{
		private readonly Dictionary<ulong, byte[]> data = new();
		public ulong? FailReadLba { get; set; }
		public bool CanWrite => true;
		public ulong TotalBlocks => blocks;
		public uint BlockSize => 512;
		public override void Initialize() { }
		public byte[] ReadBlock(ulong block, uint count)
		{
			var buffer = new byte[checked((int)(count * 512))];
			if (!ReadBlock(block, count, buffer)) throw new IOException();
			return buffer;
		}
		public bool ReadBlock(ulong block, uint count, byte[] buffer)
		{
			if (block > blocks || count > blocks - block || (ulong)buffer.Length < (ulong)count * 512 || (FailReadLba.HasValue && FailReadLba.Value >= block && FailReadLba.Value - block < count)) return false;
			for (var i = 0u; i < count; i++)
				if (data.TryGetValue(block + i, out var sector)) Array.Copy(sector, 0, buffer, i * 512, 512);
			return true;
		}
		public bool WriteBlock(ulong block, uint count, byte[] buffer)
		{
			if (block > blocks || count > blocks - block || (ulong)buffer.Length < (ulong)count * 512) return false;
			for (var i = 0u; i < count; i++)
			{
				var sector = new byte[512];
				Array.Copy(buffer, i * 512, sector, 0, 512);
				data[block + i] = sector;
			}
			return true;
		}
	}
}
