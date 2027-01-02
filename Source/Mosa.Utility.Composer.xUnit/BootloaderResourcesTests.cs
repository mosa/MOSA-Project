// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Composer.xUnit;

public sealed class BootloaderResourcesTests
{
	[Theory]
	[InlineData("Pxe.BOOTX64.EFI", 241664)]
	[InlineData("Pxe.BOOTAA64.EFI", 204800)]
	[InlineData("Pxe.limine-bios-pxe.bin", 25991)]
	[InlineData("Limine.limine-bios.sys", 355740)]
	[InlineData("Limine.BOOTX64.EFI", 409600)]
	[InlineData("Limine.limine-bios-hdd.bin", 26391)]
	public void OpensEachEmbeddedBootloaderResource(string logicalName, long expectedLength)
	{
		using var stream = BootloaderResources.Open(logicalName);

		Assert.Equal(expectedLength, stream.Length);
	}

	[Fact]
	public void UnknownResourceNameFailsWithSupportedNames()
	{
		var error = Assert.Throws<ArgumentException>(() => BootloaderResources.Open("missing.bin"));

		Assert.Contains("Pxe.BOOTX64.EFI", error.Message);
		Assert.Contains("Limine.BOOTX64.EFI", error.Message);
	}
}
