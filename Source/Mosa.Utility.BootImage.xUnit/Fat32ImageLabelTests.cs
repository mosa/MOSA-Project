// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;
using Mosa.DeviceSystem.Disks;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class Fat32ImageLabelTests
{
	[Theory]
	[InlineData(ImageFirmware.Bios, "")]
	[InlineData(ImageFirmware.Bios, null)]
	[InlineData(ImageFirmware.Uefi, "")]
	[InlineData(ImageFirmware.Uefi, null)]
	public void EmptyOrNullFat32LabelUsesDefaultBpbLabelWithoutRootEntry(ImageFirmware firmware, string label)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-fat32-empty-label-{Guid.NewGuid():N}.img");
		try
		{
			Generator.Create(new BootImageOptions
			{
				DiskImageFileName = path,
				ImageFirmware = firmware,
				VolumeLabel = label
			});

			using var image = File.OpenRead(path);
			var mbr = ReadSector(image, 0);
			var partitionStart = firmware == ImageFirmware.Bios
				? Read32(mbr, 446 + 8)
				: Read64(ReadSector(image, 2), 32);
			var boot = ReadSector(image, partitionStart);
			Assert.Equal("NO NAME    ", Encoding.ASCII.GetString(boot, 71, 11));

			var reservedSectors = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
			var fatCount = boot[16];
			var sectorsPerFat = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
			var sectorsPerCluster = boot[13];
			var rootCluster = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(44)) & 0x0FFFFFFF;
			var firstDataLba = partitionStart + reservedSectors + (ulong)fatCount * sectorsPerFat;
			var rootLba = firstDataLba + (ulong)(rootCluster - 2) * sectorsPerCluster;
			var root = ReadSectors(image, rootLba, sectorsPerCluster);
			Assert.Equal((byte)0, root[0]);
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static byte[] ReadSector(Stream stream, ulong lba) => ReadSectors(stream, lba, 1);

	private static byte[] ReadSectors(Stream stream, ulong lba, uint count)
	{
		var data = new byte[checked((int)((ulong)count * 512))];
		stream.Position = checked((long)(lba * 512));
		stream.ReadExactly(data);
		return data;
	}

	private static uint Read32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
	private static ulong Read64(byte[] data, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(offset));
}
