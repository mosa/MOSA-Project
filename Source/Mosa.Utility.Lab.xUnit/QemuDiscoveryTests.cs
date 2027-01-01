// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class QemuDiscoveryTests
{
	[Fact]
	public void ExplicitExecutableTakesPrecedence()
	{
		var config = new DeviceConfig { Platform = "x86", QemuExe = "custom-qemu" };

		Assert.Equal("custom-qemu", QemuDevice.FindExecutable(config));
	}

	[Theory]
	[InlineData("x86", "qemu-system-i386")]
	[InlineData("x64", "qemu-system-x86_64")]
	[InlineData("arm32", "qemu-system-arm")]
	[InlineData("arm64", "qemu-system-aarch64")]
	[InlineData("riscv64", "qemu-system-riscv64")]
	[InlineData("RISCV64", "qemu-system-riscv64")]
	[InlineData("ARM32", "qemu-system-arm")]
	[InlineData("ARM64", "qemu-system-aarch64")]
	public void AutomaticDiscoveryUsesSharedAppLocations(string arch, string fallback)
	{
		var expected = AppLocations.FindQemuExecutable(arch) ?? fallback;

		Assert.Equal(expected, QemuDevice.FindExecutable(new DeviceConfig { Platform = arch }));
	}
}
