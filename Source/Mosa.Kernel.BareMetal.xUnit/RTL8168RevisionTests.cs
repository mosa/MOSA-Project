// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.Realtek;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class RTL8168RevisionTests
{
	[Theory]
	[InlineData(0x54100000u)]
	[InlineData(0xD41FFFFFu)]
	public void RecognizesRTL8111HByHardwareRevisionBits(uint transmitConfiguration)
	{
		Assert.True(RTL8168Revision.IsRTL8111H(0x10EC, 0x8168, transmitConfiguration));
	}

	[Theory]
	[InlineData(0x10EC, 0x8168, 0x54000000u)]
	[InlineData(0x10EC, 0x8168, 0x54A00000u)]
	[InlineData(0x10EC, 0x8168, 0x54B00000u)]
	[InlineData(0x10EC, 0x8168, 0x4C000000u)]
	[InlineData(0x10EC, 0x8168, 0xFFFFFFFFu)]
	[InlineData(0x10EC, 0x8136, 0x54100000u)]
	[InlineData(0x8086, 0x8168, 0x54100000u)]
	public void RejectsOtherRevisionsDevicesAndFailedReads(ushort vendorId, ushort deviceId, uint transmitConfiguration)
	{
		Assert.False(RTL8168Revision.IsRTL8111H(vendorId, deviceId, transmitConfiguration));
	}
}
