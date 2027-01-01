// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public sealed class CheckOptionsTests
{
	[Theory]
	[InlineData("x86", "qemu")]
	[InlineData("x64", "qemu")]
	[InlineData("ARM32", "qemu")]
	[InlineData("RISCV64", "qemu")]
	public void ExposedQemuPlatformsAreAccepted(string platform, string emulator)
	{
		var settings = new MosaSettings { Platform = platform, Emulator = emulator };
		Assert.Null(CheckOptions.Verify(settings));
	}

	[Fact]
	public void RISCV64RejectsNonQemuAndUnknownPlatformsRemainRejected()
	{
		Assert.Equal("RISCV64 currently supports only QEMU", CheckOptions.Verify(new MosaSettings { Platform = "RISCV64", Emulator = "bochs" }));
		Assert.Equal("Platform not supported: MIPS", CheckOptions.Verify(new MosaSettings { Platform = "MIPS", Emulator = "qemu" }));
	}
}
