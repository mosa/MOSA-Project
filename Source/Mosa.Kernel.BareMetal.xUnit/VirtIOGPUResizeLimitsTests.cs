// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.VirtIO.Devices;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class VirtIOGPUResizeLimitsTests
{
	[Theory]
	[InlineData(320u, 240u, true)]
	[InlineData(1280u, 720u, true)]
	[InlineData(1920u, 1080u, true)]
	[InlineData(1920u, 1200u, true)]
	[InlineData(3840u, 2160u, true)]
	[InlineData(2160u, 3840u, true)]
	[InlineData(4096u, 2160u, true)]
	[InlineData(2160u, 4096u, true)]
	[InlineData(319u, 240u, false)]
	[InlineData(320u, 239u, false)]
	[InlineData(4097u, 2160u, false)]
	[InlineData(2160u, 4097u, false)]
	[InlineData(4096u, 2161u, false)]
	[InlineData(4096u, 4096u, false)]
	[InlineData(uint.MaxValue, uint.MaxValue, false)]
	public void SupportsOnlyBoundedDisplaySizes(uint width, uint height, bool expected)
	{
		Assert.Equal(expected, VirtIOGPUResizeLimits.Supports(width, height));
	}

	[Fact]
	public void ReservedCapacityFitsLargestAcceptedFramebuffer()
	{
		Assert.Equal(4096u * 2160u * 4u, VirtIOGPUResizeLimits.Capacity);
	}
}
