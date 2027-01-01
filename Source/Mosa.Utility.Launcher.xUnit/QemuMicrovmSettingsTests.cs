// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public sealed class QemuMicrovmSettingsTests
{
	[Theory]
	[InlineData("pvh", 1)]
	[InlineData("PVH", 1)]
	public void AcceptsSupportedDirectBootProfiles(string protocol, int cores)
	{
		var settings = CreateSettings(protocol, cores);
		var arguments = QemuMicrovmSettings.GetMachineArguments(settings);
		Assert.Contains("-M microvm,acpi=off,pic=on,pit=on,rtc=on", arguments);
		Assert.Contains("-global virtio-mmio.force-legacy=off", arguments);
	}

	[Fact]
	public void OmitsModernTransportFlagWithoutMmioNetwork()
	{
		var settings = CreateSettings("pvh", 1);
		settings.EmulatorNetwork = "none";
		var arguments = QemuMicrovmSettings.GetMachineArguments(settings);
		Assert.DoesNotContain("force-legacy", arguments);
	}

	[Theory]
	[InlineData("v2", 1, "bios", "none", "virtio-net-mmio", "x86", "bin")]
	[InlineData("v1", 1, "bios", "none", "virtio-net-mmio", "x86", "bin")]
	[InlineData("v1", 2, "bios", "none", "virtio-net-mmio", "x86", "bin")]
	[InlineData("pvh", 2, "bios", "none", "virtio-net-mmio", "x86", "bin")]
	[InlineData("pvh", 1, "uefi", "none", "virtio-net-mmio", "x86", "bin")]
	[InlineData("pvh", 1, "bios", "std", "virtio-net-mmio", "x86", "bin")]
	[InlineData("pvh", 1, "bios", "virtio", "virtio-net-mmio", "x86", "bin")]
	[InlineData("v1", 1, "bios", "none", "e1000", "x86", "bin")]
	[InlineData("v1", 1, "bios", "none", "virtio-net-mmio", "x64", "bin")]
	[InlineData("v1", 1, "bios", "none", "virtio-net-mmio", "x86", "img")]
	public void RejectsUnsupportedMicrovmProfiles(string protocol, int cores, string firmware, string graphics,
		string network, string platform, string imageFormat)
	{
		var settings = CreateSettings(protocol, cores);
		settings.ImageFirmware = firmware;
		settings.EmulatorGraphics = graphics;
		settings.EmulatorNetwork = network;
		settings.Platform = platform;
		settings.ImageFormat = imageFormat;
		Assert.Throws<NotSupportedException>(() => QemuMicrovmSettings.Validate(settings));
	}

	[Fact]
	public void InjectsRequiredSingleProcessorTimerCapability()
	{
		var settings = CreateSettings("pvh", 1);
		var commandLine = QemuMicrovmSettings.GetKernelCommandLine(settings, "serialdebug,network-probe=1");
		Assert.Equal("serialdebug,network-probe=1,secondary-processors=0,microvm-legacy-timer=1", commandLine);
		Assert.Equal("secondary-processors=0,microvm-legacy-timer=1", QemuMicrovmSettings.GetKernelCommandLine(settings, null));
	}

	[Fact]
	public void RejectsMmioNetworkOutsideMicrovm()
	{
		var settings = CreateSettings("pvh", 1);
		settings.EmulatorMachine = "pc";
		Assert.Throws<NotSupportedException>(() => QemuMicrovmSettings.Validate(settings));
	}

	private static MosaSettings CreateSettings(string protocol, int cores)
	{
		return new MosaSettings
		{
			EmulatorMachine = "microvm",
			MultibootVersion = protocol,
			EmulatorCores = cores,
			ImageFirmware = "bios",
			EmulatorGraphics = "none",
			EmulatorNetwork = "virtio-net-mmio",
			Platform = "x86",
			ImageFormat = "bin"
		};
	}
}
