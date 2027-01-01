// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class QemuDisplayTests
{
	[Theory]
	[InlineData(1920, 1080, 1536, 864)]
	[InlineData(2560, 1440, 2048, 1152)]
	[InlineData(1366, 768, 1092, 614)]
	public void DefaultResolutionUsesEightyPercentOfWorkArea(int width, int height, int expectedWidth, int expectedHeight)
	{
		Assert.Equal((expectedWidth, expectedHeight), QemuDevice.GetDefaultDisplaySize(width, height));
	}

	[Theory]
	[InlineData("gtk", true)]
	[InlineData("gtk,gl=off", true)]
	[InlineData("sdl", true)]
	[InlineData("none", false)]
	[InlineData("vnc=:1", false)]
	[InlineData(null, false)]
	public void OnlyLocalDisplaysArePositioned(string display, bool expected)
	{
		Assert.Equal(expected, QemuDevice.IsLocalDisplay(display));
	}

	[Theory]
	[InlineData("x86", null, "VGA")]
	[InlineData("x64", "-device virtio-vga,xres=1024,yres=768", "virtio-vga")]
	[InlineData("x86", "-vga virtio", "virtio-vga")]
	public void DefaultResolutionIsProvidedAsOverridableQemuGlobals(string arch, string extra, string driver)
	{
		var args = new List<string>();
		var config = new DeviceConfig { Platform = arch, QemuExtra = extra };

		QemuDevice.AddDisplayDefaults(args, config, 1536, 864);

		Assert.Equal(new[] { "-global", $"{driver}.xres=1536", "-global", $"{driver}.yres=864" }, args);
	}

	[Theory]
	[InlineData("arm32")]
	[InlineData("arm64")]
	public void OtherArchitecturesDoNotReceivePcVgaDefaults(string arch)
	{
		var args = new List<string>();

		QemuDevice.AddDisplayDefaults(args, new DeviceConfig { Platform = arch }, 1536, 864);

		Assert.Empty(args);
	}
}
