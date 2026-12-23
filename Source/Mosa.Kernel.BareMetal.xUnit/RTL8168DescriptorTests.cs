// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.Realtek;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class RTL8168DescriptorTests
{
	[Fact]
	public void ReceiveDescriptorsTransferOwnershipAndMarkOnlyRingEnd()
	{
		Assert.Equal(0x80000800u, RTL8168Descriptors.ReceiveBufferCommand(2048, false));
		Assert.Equal(0xC0000800u, RTL8168Descriptors.ReceiveBufferCommand(2048, true));
		Assert.Throws<ArgumentOutOfRangeException>(() => RTL8168Descriptors.ReceiveBufferCommand(0, false));
		Assert.Throws<ArgumentOutOfRangeException>(() => RTL8168Descriptors.ReceiveBufferCommand(8192, false));
	}

	[Fact]
	public void TransmitDescriptorsMarkWholeFrameAndRingEnd()
	{
		Assert.Equal(0xB000003Cu, RTL8168Descriptors.TransmitCommand(60, false));
		Assert.Equal(0xF00005EAu, RTL8168Descriptors.TransmitCommand(1514, true));
		Assert.Throws<ArgumentOutOfRangeException>(() => RTL8168Descriptors.TransmitCommand(0, false));
		Assert.Throws<ArgumentOutOfRangeException>(() => RTL8168Descriptors.TransmitCommand(8192, false));
	}

	[Fact]
	public void CompletedFrameExcludesFcsAndAcceptsRingEnd()
	{
		Assert.True(RTL8168Descriptors.TryGetReceivedFrameLength(0x70000040, 2048, 60, out var length));
		Assert.Equal(60u, length);
	}

	[Fact]
	public void ReceiveLengthUpperBitIsNotMisclassifiedAsChecksumError()
	{
		Assert.True(RTL8168Descriptors.TryGetReceivedFrameLength(0x30002040u, 0x3FFFu, 0x3FFFu, out var length));
		Assert.Equal(0x203Cu, length);
	}

	[Theory]
	[InlineData(0xB0000040u, 2048u, 2048u)]
	[InlineData(0x10000040u, 2048u, 2048u)]
	[InlineData(0x20000040u, 2048u, 2048u)]
	[InlineData(0x30100040u, 2048u, 2048u)]
	[InlineData(0x30200040u, 2048u, 2048u)]
	[InlineData(0x30080040u, 2048u, 2048u)]
	[InlineData(0x30040040u, 2048u, 2048u)]
	[InlineData(0x38000040u, 2048u, 2048u)]
	[InlineData(0x30000004u, 2048u, 2048u)]
	[InlineData(0x30000801u, 2048u, 2048u)]
	[InlineData(0x30002040u, 2048u, 2048u)]
	[InlineData(0x30000040u, 2048u, 59u)]
	public void RejectsOwnedFragmentedErroredOrOversizedFrames(uint status, uint bufferLength, uint destinationLength)
	{
		Assert.False(RTL8168Descriptors.TryGetReceivedFrameLength(status, bufferLength, destinationLength, out var length));
		Assert.Equal(0u, length);
	}
}
