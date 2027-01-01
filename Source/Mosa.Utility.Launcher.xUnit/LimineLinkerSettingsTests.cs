// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public class LimineLinkerSettingsTests
{
	private const ulong HigherHalf = 0xffffffff80000000;

	[Theory]
	[InlineData("elf64", HigherHalf, "-x64")]
	[InlineData("elf64", HigherHalf, "-x64", "-uefi")]
	[InlineData("elf64", HigherHalf, "-arm64", "-uefi")]
	[InlineData("elf32", 0x00400000UL, "-x86")]
	[InlineData("elf32", 0x00400000UL, "-arm64")]
	[InlineData("elf32", 0x00400000UL, "-x64", "-s", "Linker.Format=elf32")]
	[InlineData("elf64", 0x00200000UL, "-x64", "-base", "0x00200000")]
	public void AppliesHigherHalfLayoutForLimine(string format, ulong baseAddress, params string[] arguments)
	{
		var settings = Load(arguments);
		settings.ApplyLimineLinkerDefaults();

		Assert.Equal(format, settings.LinkerFormat);
		Assert.Equal(baseAddress, settings.BaseAddress);
	}

	[Theory]
	[InlineData("0xffffffff80000000")]
	[InlineData("0XFFFFFFFF80000000")]
	[InlineData("18446744071562067968")]
	public void BaseAddressAcceptsHexadecimalAndDecimal(string value)
	{
		Assert.Equal(HigherHalf, Load("-base", value).BaseAddress);
	}

	private static MosaSettings Load(params string[] arguments)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(arguments);
		settings.NormalizeSettings();
		return settings;
	}
}
