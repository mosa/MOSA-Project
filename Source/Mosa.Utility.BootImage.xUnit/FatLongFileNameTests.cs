// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class FatLongFileNameTests
{
	private static readonly int[] Offsets = [1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30];

	[Theory]
	[InlineData("limine.conf", "LIMINE~1CON")]
	[InlineData("limine-bios.sys", "LIMINE~1SYS")]
	[InlineData("abcdefghijklm", "ABCDEF~1   ")]
	[InlineData("abcdefghijklmN", "ABCDEF~1   ")]
	[InlineData("Unicode-\u00e9-\ud83d\ude80.bin", "UNICOD~1BIN")]
	public void EncodesOrderedEntriesWithShortNameChecksum(string name, string alias)
	{
		var entries = FatLongFileName.Encode(name, alias);
		var expectedCount = (name.Length + 12) / 13;
		Assert.Equal(expectedCount, entries.Length);
		byte checksum = 0;
		foreach (var value in Encoding.ASCII.GetBytes(alias))
			checksum = (byte)(((checksum & 1) << 7) + (checksum >> 1) + value);

		var decoded = new char[entries.Length * 13];
		for (var index = 0; index < entries.Length; index++)
		{
			var entry = entries[index];
			var sequence = entries.Length - index;
			Assert.Equal(32, entry.Length);
			Assert.Equal((byte)(sequence | (index == 0 ? 0x40 : 0)), entry[0]);
			Assert.Equal(0x0f, entry[11]);
			Assert.Equal(0, entry[12]);
			Assert.Equal(checksum, entry[13]);
			Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(26, 2)));
			for (var offset = 0; offset < 13; offset++)
				decoded[(sequence - 1) * 13 + offset] = (char)BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(Offsets[offset], 2));
		}

		Assert.Equal(name, new string(decoded, 0, name.Length));
		if (decoded.Length > name.Length)
		{
			Assert.Equal('\0', decoded[name.Length]);
			Assert.All(decoded.Skip(name.Length + 1), value => Assert.Equal('\uffff', value));
		}
	}

	[Fact]
	public void EncodesMaximumLengthInTwentyEntries()
	{
		var entries = FatLongFileName.Encode(new string('a', 255), "AAAAAA~1   ");
		Assert.Equal(20, entries.Length);
		Assert.Equal(0x54, entries[0][0]);
		Assert.Equal(1, entries[^1][0]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("name.")]
	[InlineData("name ")]
	[InlineData("a/b")]
	[InlineData("a:b")]
	[InlineData("a?b")]
	[InlineData("a\u0001b")]
	public void RejectsInvalidLongNames(string name)
	{
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode(name, "LIMINE~1SYS"));
	}

	[Fact]
	public void RejectsTooLongNameAndInvalidAlias()
	{
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode(new string('a', 256), "LIMINE~1SYS"));
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode(new string(['a', '\ud800', 'b']), "LIMINE~1SYS"));
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode("a\uffffb", "LIMINE~1SYS"));
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode("limine.conf", "short"));
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode("limine.conf", "LIMINE~\u00e9SYS"));
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode("limine.conf", "AB CD   SYS"));
		Assert.Throws<ArgumentException>(() => FatLongFileName.Encode("limine.conf", "           "));
	}
}
