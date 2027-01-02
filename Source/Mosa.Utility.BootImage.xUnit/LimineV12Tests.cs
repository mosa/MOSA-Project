// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Security.Cryptography;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class LimineV12Tests
{
	private const int SectorSize = 512;

	[Fact]
	public void DeployPreservesMbrAndPartitionAndWritesOfficialStageTwo()
	{
		var image = CreateImage(2048, 4096);
		var path = Path.GetTempFileName();
		try
		{
			File.WriteAllBytes(path, image);
			LimineV12.Deploy(path);
			var result = File.ReadAllBytes(path);
			using var resource = typeof(LimineV12).Assembly.GetManifestResourceStream("Mosa.Utility.BootImage.limine-v12-bios-hdd.bin");
			Assert.NotNull(resource);
			var payload = new byte[resource.Length];
			resource.ReadExactly(payload);
			Assert.Equal("66D52C3C200EEB849C110C52F4CED196D8265C86A493E99200E42FAD33F4EA91", Convert.ToHexString(SHA256.HashData(payload)));
			Assert.Equal(image[218..224], result[218..224]);
			Assert.Equal(image[440..510], result[440..510]);
			Assert.Equal((ulong)4096, BinaryPrimitives.ReadUInt64LittleEndian(result.AsSpan(0x1a4)));
			Assert.Equal(payload[512..], result[4096..(4096 + payload.Length - 512)]);
			Assert.Equal(image[(2048 * SectorSize)..], result[(2048 * SectorSize)..]);
			Assert.Equal(image[512..4096], result[512..4096]);

			var expected = image.ToArray();
			payload.AsSpan(0, SectorSize).CopyTo(expected);
			image.AsSpan(218, 6).CopyTo(expected.AsSpan(218));
			image.AsSpan(440, 70).CopyTo(expected.AsSpan(440));
			BinaryPrimitives.WriteUInt64LittleEndian(expected.AsSpan(0x1a4), 4096);
			payload.AsSpan(SectorSize).CopyTo(expected.AsSpan(4096));
			Assert.Equal(expected, result);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData(2048, true)]
	[InlineData(40, false)]
	public void DeployToGptPlacesStageTwoAfterTheEntryArray(uint partitionStart, bool fits)
	{
		var image = CreateImage(2048, 4096);
		Array.Clear(image, SectorSize, 2048 * SectorSize - SectorSize);
		image[450] = 0xee;
		"EFI PART"u8.CopyTo(image.AsSpan(SectorSize));
		BinaryPrimitives.WriteUInt64LittleEndian(image.AsSpan(SectorSize + 72), 2);
		BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(SectorSize + 80), 128);
		BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(SectorSize + 84), 128);
		image[2 * SectorSize] = 1;
		BinaryPrimitives.WriteUInt64LittleEndian(image.AsSpan(2 * SectorSize + 32), partitionStart);

		using var stream = new MemoryStream();
		stream.Write(image);

		if (!fits)
		{
			Assert.Throws<InvalidDataException>(() => LimineV12.Deploy(stream));
			Assert.Equal(image, stream.ToArray());
			return;
		}

		LimineV12.Deploy(stream);

		var result = stream.ToArray();
		using var resource = typeof(LimineV12).Assembly.GetManifestResourceStream("Mosa.Utility.BootImage.limine-v12-bios-hdd.bin");
		var payload = new byte[resource.Length];
		resource.ReadExactly(payload);
		var stageOffset = 34 * SectorSize;
		Assert.Equal((ulong)stageOffset, BinaryPrimitives.ReadUInt64LittleEndian(result.AsSpan(0x1a4)));
		Assert.Equal(payload[512..], result[stageOffset..(stageOffset + payload.Length - 512)]);
		Assert.Equal(image[440..stageOffset], result[440..stageOffset]);
		Assert.Equal(image[(2048 * SectorSize)..], result[(2048 * SectorSize)..]);
	}

	[Theory]
	[InlineData("signature")]
	[InlineData("gap")]
	[InlineData("protective")]
	[InlineData("inactive")]
	[InlineData("out-of-bounds")]
	[InlineData("truncated")]
	[InlineData("occupied")]
	public void InvalidImagesAreRejectedWithoutChanges(string defect)
	{
		var image = CreateImage(2048, 4096);
		switch (defect)
		{
			case "occupied": image[4096] = 1; break;
			case "signature": image[510] = 0; break;
			case "gap": BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(454), 62); break;
			case "protective": image[450] = 0xee; break;
			case "inactive": image[446] = 0; break;
			case "out-of-bounds": BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(458), uint.MaxValue); break;
			case "truncated": image = image[..4096]; break;
		}

		var path = Path.GetTempFileName();
		try
		{
			File.WriteAllBytes(path, image);
			Assert.Throws<InvalidDataException>(() => LimineV12.Deploy(path));
			Assert.Equal(image, File.ReadAllBytes(path));
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static byte[] CreateImage(uint partitionStart, uint partitionLength)
	{
		var image = new byte[(partitionStart + partitionLength) * SectorSize];
		for (var index = 0; index < image.Length; index++)
			image[index] = (byte)(index * 31 + 7);

		Array.Clear(image, 4096, 63 * SectorSize - 4096);
		Array.Clear(image, 446, 64);
		image[446] = 0x80;
		image[450] = 0x0c;
		BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(454), partitionStart);
		BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(458), partitionLength);
		image[510] = 0x55;
		image[511] = 0xaa;
		return image;
	}
}
