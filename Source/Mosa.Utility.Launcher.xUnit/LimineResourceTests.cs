// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Security.Cryptography;
using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public sealed class LimineResourceTests
{
	[Theory]
	[InlineData("limine.sys", "DBFF0646E0C78C3E8195851B9450931430467FA04DC79F0CF33C0EECEFA68905")]
	[InlineData("BOOTX64.EFI", "1E25258F3A0E41B4CFA0BF1166B567A882808907DA07B59F864BA2F823517884")]
	[InlineData("BOOTAA64.EFI", "E58A98D202CE2DE68856C44663F38CBC6B165A5EC063926B3102B0211F95D9CD")]
	[InlineData("limine-v12-bios.sys", "B1BBA82BCB9088EA9D0B6089598AAA0C5FFF0F26B0820B9BABEB50146B408E55")]
	[InlineData("BOOTX64-v12.EFI", "B44200C2EEA9016FBE4DF96B532A2F76DCD46401EA41C381CB9E9B965052B75C")]
	public void EmbeddedLimineResourceMatchesItsVersion(string name, string expectedHash)
	{
		using var stream = typeof(Builder).Assembly.GetManifestResourceStream($"Mosa.Utility.Launcher.Resources.limine.{name}");

		Assert.NotNull(stream);
		Assert.Equal(expectedHash, Convert.ToHexString(SHA256.HashData(stream)));
	}
}
