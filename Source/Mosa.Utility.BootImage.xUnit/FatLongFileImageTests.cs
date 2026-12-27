// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;
using Mosa.Compiler.Common;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class FatLongFileImageTests
{
	private static readonly int[] Offsets = [1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30];

	[Theory]
	[InlineData(ImageFirmware.Bios)]
	[InlineData(ImageFirmware.Uefi)]
	public void RootLongNamesSurviveDirectoryClusterBoundary(ImageFirmware firmware)
	{
		var path = Path.GetTempFileName();
		try
		{
			var options = new BootImageOptions { DiskImageFileName = path, ImageFirmware = firmware, RootLongFileNames = true };
			for (var index = 0; index < 15; index++)
				options.IncludeFiles.Add(new IncludeFile($"F{index}.TXT", new byte[] { (byte)index }));
			options.IncludeFiles.Add(new IncludeFile("limine.conf", Encoding.ASCII.GetBytes("config")));
			options.IncludeFiles.Add(new IncludeFile("limine-bios.sys", Encoding.ASCII.GetBytes("bootloader")));
			options.IncludeFiles.Add(new IncludeFile("~0000000.LNG", Encoding.ASCII.GetBytes("collision")));
			Generator.Create(options);

			using var image = File.OpenRead(path);
			var boot = ReadSector(image, 2048);
			var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
			var fatStart = 2048u + reserved;
			var fatSize = BinaryPrimitives.ReadUInt32LittleEndian(boot.AsSpan(36));
			var dataStart = fatStart + boot[16] * fatSize;
			var fat = ReadSector(image, fatStart);
			var first = ReadSector(image, dataStart);
			var next = BinaryPrimitives.ReadUInt32LittleEndian(fat.AsSpan(8)) & 0x0fffffff;
			Assert.InRange(next, 3u, 0x0ffffff6u);
			var second = ReadSector(image, dataStart + (next - 2) * boot[13]);
			var entries = first.Concat(second).ToArray();
			Assert.Equal("limine.conf", Decode(entries, 15, 1));
			Assert.Equal("limine-bios.sys", Decode(entries, 17, 2));
			Assert.Equal("~0000000LNG", Encoding.ASCII.GetString(entries, 20 * 32, 11));
			Assert.Equal("config", ReadContent(image, entries, 16, dataStart, boot[13]));
			Assert.Equal("bootloader", ReadContent(image, entries, 19, dataStart, boot[13]));
			Assert.Equal("collision", ReadContent(image, entries, 20, dataStart, boot[13]));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(FileSystem.FAT12, 10240u, ImageFirmware.Bios)]
	[InlineData(FileSystem.FAT16, 67584u, ImageFirmware.Bios)]
	[InlineData(FileSystem.FAT12, 10240u, ImageFirmware.Uefi)]
	[InlineData(FileSystem.FAT16, 67584u, ImageFirmware.Uefi)]
	public void RootLongNamesAreReadableOnFixedRootFileSystems(FileSystem fileSystem, uint blocks, ImageFirmware firmware)
	{
		var path = Path.GetTempFileName();
		try
		{
			var options = new BootImageOptions { DiskImageFileName = path, ImageFirmware = firmware, FileSystem = fileSystem, BlockCount = blocks, RootLongFileNames = true };
			options.IncludeFiles.Add(new IncludeFile("limine.conf", Encoding.ASCII.GetBytes("config")));
			options.IncludeFiles.Add(new IncludeFile("limine-bios.sys", Encoding.ASCII.GetBytes("bootloader")));
			Generator.Create(options);

			using var image = File.OpenRead(path);
			var boot = ReadSector(image, 2048);
			var reserved = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(14));
			var fatSize = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(22));
			var rootStart = 2048u + reserved + (uint)(boot[16] * fatSize);
			var rootEntries = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(17));
			var rootSectors = (uint)(rootEntries * 32 + 511) / 512;
			var entries = new byte[rootSectors * 512];
			image.Position = (long)rootStart * 512;
			image.ReadExactly(entries);
			var configIndex = FindAlias(entries, "~0000000LNG");
			var loaderIndex = FindAlias(entries, "~0000002LNG");
			Assert.Equal("limine.conf", Decode(entries, configIndex - 1, 1));
			Assert.Equal("limine-bios.sys", Decode(entries, loaderIndex - 2, 2));
			Assert.Equal("config", ReadContent(image, entries, configIndex, rootStart + rootSectors, boot[13]));
			Assert.Equal("bootloader", ReadContent(image, entries, loaderIndex, rootStart + rootSectors, boot[13]));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void InvalidLongNamesOrFullFixedRootDoNotReplaceExistingImage(bool fullRoot)
	{
		var path = Path.GetTempFileName();
		try
		{
			File.WriteAllText(path, "original");
			var options = new BootImageOptions { DiskImageFileName = path, ImageFirmware = ImageFirmware.Bios, FileSystem = FileSystem.FAT12, RootLongFileNames = true };
			if (fullRoot)
			{
				for (var index = 0; index < 512; index++)
					options.IncludeFiles.Add(new IncludeFile($"F{index}.TXT", [1]));
			}
			else
			{
				options.IncludeFiles.Add(new IncludeFile("bad?.conf", [1]));
			}

			Assert.Throws<ArgumentException>(() => Generator.Create(options));
			Assert.Equal("original", File.ReadAllText(path));
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static int FindAlias(byte[] entries, string alias)
	{
		for (var index = 0; index < entries.Length / 32; index++)
		{
			if (Encoding.ASCII.GetString(entries, index * 32, 11) == alias)
				return index;
		}

		throw new InvalidOperationException($"Missing directory entry: {alias}");
	}

	private static string Decode(byte[] directory, int start, int count)
	{
		var chars = new char[count * 13];
		var alias = directory.AsSpan((start + count) * 32, 11);
		byte checksum = 0;
		foreach (var value in alias)
			checksum = (byte)(((checksum & 1) << 7) + (checksum >> 1) + value);

		for (var index = 0; index < count; index++)
		{
			var entry = directory.AsSpan((start + index) * 32, 32);
			var sequence = count - index;
			Assert.Equal((byte)(sequence | (index == 0 ? 0x40 : 0)), entry[0]);
			Assert.Equal(0x0f, entry[11]);
			Assert.Equal(checksum, entry[13]);
			for (var character = 0; character < 13; character++)
				chars[(sequence - 1) * 13 + character] = (char)BinaryPrimitives.ReadUInt16LittleEndian(entry[Offsets[character]..]);
		}

		return new string(chars).Split('\0')[0];
	}

	private static string ReadContent(Stream image, byte[] directory, int index, uint dataStart, byte sectorsPerCluster)
	{
		var entry = directory.AsSpan(index * 32, 32);
		var cluster = ((uint)BinaryPrimitives.ReadUInt16LittleEndian(entry[20..]) << 16) | BinaryPrimitives.ReadUInt16LittleEndian(entry[26..]);
		var length = BinaryPrimitives.ReadUInt32LittleEndian(entry[28..]);
		Assert.InRange(length, 1u, 512u);
		Assert.True(cluster >= 2);
		var data = ReadSector(image, dataStart + (cluster - 2) * sectorsPerCluster);
		return Encoding.ASCII.GetString(data, 0, (int)length);
	}

	private static byte[] ReadSector(Stream image, uint sector)
	{
		var data = new byte[512];
		image.Position = (long)sector * 512;
		image.ReadExactly(data);
		return data;
	}
}
