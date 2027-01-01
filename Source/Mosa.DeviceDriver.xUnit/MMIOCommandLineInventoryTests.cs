// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.HardwareAbstraction;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class MMIOCommandLineInventoryTests
{
	[Fact]
	public void ParsesQemuAndFirecrackerDeviceForms()
	{
		var devices = MMIOCommandLineInventory.Parse(
			"console=ttyS0 virtio_mmio.device=512@0xfeb00e00:12 virtio_mmio.device=4K@0xd0000000:5", polling: true);

		Assert.Equal(2, devices.Count);
		Assert.Equal(0xFEB00E00UL, devices[0].PhysicalBase);
		Assert.Equal(512UL, devices[0].Size);
		Assert.True(devices[0].Polling);
		Assert.Equal(0xD0000000UL, devices[1].PhysicalBase);
		Assert.Equal(4096UL, devices[1].Size);
	}

	[Fact]
	public void ParsesInterruptDescriptorWhenNotPolling()
	{
		var device = Assert.Single(MMIOCommandLineInventory.Parse("virtio_mmio.device=4K@0xc0001000:5"));
		var interrupt = Assert.NotNull(device.Interrupt);
		Assert.Equal(5u, interrupt.GlobalSystemInterrupt);
		Assert.Equal(InterruptTrigger.Level, interrupt.Trigger);
		Assert.Equal(InterruptPolarity.ActiveHigh, interrupt.Polarity);
		Assert.False(device.Polling);
	}

	[Theory]
	[InlineData("virtio_mmio.device=0x100@0xc0001000:5", 0x100UL)]
	[InlineData("virtio_mmio.device=4M@0xc0001000:5", 4UL * 1024 * 1024)]
	[InlineData("virtio_mmio.device=1G@0xc0001000:5", 1024UL * 1024 * 1024)]
	[InlineData("virtio_mmio.device=4KB@0xc0001000:5", 4096UL)]
	[InlineData("virtio_mmio.device=4KiB@0xc0001000:5", 4096UL)]
	[InlineData("virtio_mmio.device=4MiB@0xc0001000:5", 4UL * 1024 * 1024)]
	public void ParsesStandardSizeForms(string commandLine, ulong expectedSize)
		=> Assert.Equal(expectedSize, Assert.Single(MMIOCommandLineInventory.Parse(commandLine, polling: true)).Size);

	[Fact]
	public void PreservesOptionalDeviceIDAndWhitespace()
	{
		var device = Assert.Single(MMIOCommandLineInventory.Parse("\tvirtio_mmio.device=4K@0xc0001000:5:7\n", polling: true));
		Assert.Equal(7, device.PlatformDeviceID);
		Assert.Equal("virtio-mmio-0", device.InventoryID);
	}

	[Fact]
	public void AllowsDistinctSlotsSharingAMappingPage()
	{
		var devices = MMIOCommandLineInventory.Parse(
			"virtio_mmio.device=512@0xfeb00000:5 virtio_mmio.device=512@0xfeb00200:6", polling: true);
		Assert.Equal(2, devices.Count);
		Assert.Equal(0xFEB00000UL, devices[0].PhysicalBase);
		Assert.Equal(0xFEB00200UL, devices[1].PhysicalBase);
	}

	[Fact]
	public void ImplicitIDsAdvanceAfterEveryAcceptedDevice()
	{
		var devices = MMIOCommandLineInventory.Parse(
			"virtio_mmio.device=4K@0xc0001000:5 virtio_mmio.device=4K@0xc0002000:6 " +
			"virtio_mmio.device=4K@0xc0003000:7:7 virtio_mmio.device=4K@0xc0004000:8", polling: true);
		Assert.Equal(4, devices.Count);
		Assert.Equal(0, devices[0].PlatformDeviceID);
		Assert.Equal(1, devices[1].PlatformDeviceID);
		Assert.Equal(7, devices[2].PlatformDeviceID);
		Assert.Equal(8, devices[3].PlatformDeviceID);
	}

	[Theory]
	[InlineData("virtio_mmio.device=4KxB@0xc0001000:5")]
	[InlineData("virtio_mmio.device=0@0xc0001000:5")]
	[InlineData("virtio_mmio.device=4K@0x:5")]
	[InlineData("virtio_mmio.device=4K@0xc0001000")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:0")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:256")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:5:")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:5:1:2")]
	[InlineData("virtio_mmio.device=")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:5:x")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:5:0x7")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:5:4294967296")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:5:7 virtio_mmio.device=4K@0xc0002000:6:7")]
	[InlineData("virtio_mmio.device=4K@0xc0001000:5 virtio_mmio.device=512@0xc0001000:6")]
	[InlineData("virtio_mmio.device=512@0xc0001000:5 virtio_mmio.device=512@0xc0001100:6")]
	public void RejectsMalformedInventory(string commandLine)
	{
		Assert.Throws<System.ArgumentException>(() => MMIOCommandLineInventory.Parse(commandLine));
	}
}
