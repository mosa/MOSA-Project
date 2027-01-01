// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.VirtIO.Devices;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class VirtIOBlockValidationTests
{
	[Theory]
	[InlineData(100UL, 0UL, 1U, true)]
	[InlineData(100UL, 99UL, 1U, true)]
	[InlineData(100UL, 100UL, 0U, true)]
	[InlineData(100UL, 100UL, 1U, false)]
	[InlineData(100UL, 99UL, 2U, false)]
	[InlineData(100UL, 101UL, 0U, false)]
	public void ValidatesCapacityRange(ulong capacity, ulong block, uint count, bool expected)
	{
		Assert.Equal(expected, VirtIOBlockValidation.IsValidRange(capacity, block, count));
	}

	[Theory]
	[InlineData(0U, 512U, 0, true, 0U)]
	[InlineData(1U, 512U, 512, true, 512U)]
	[InlineData(2U, 512U, 1024, true, 1024U)]
	[InlineData(2U, 512U, 1023, false, 0U)]
	[InlineData(0U, 0U, 0, false, 0U)]
	[InlineData(uint.MaxValue, 512U, int.MaxValue, false, 0U)]
	public void ValidatesTransferBufferSize(uint sectors, uint sectorSize, int bufferLength, bool expected, uint expectedBytes)
	{
		Assert.Equal(expected, VirtIOBlockValidation.TryGetTransferByteCount(sectors, sectorSize, bufferLength, out var byteCount));
		Assert.Equal(expectedBytes, byteCount);
	}

	[Theory]
	[InlineData(0U, 1U, 1U, true)]
	[InlineData(0U, 513U, 513U, true)]
	[InlineData(1U, 513U, 513U, false)]
	[InlineData(0U, 1U, 513U, false)]
	[InlineData(0U, 512U, 513U, false)]
	public void ValidatesUsedRingCompletion(uint descriptorId, uint actualLength, uint minimumLength, bool expected)
	{
		Assert.Equal(expected, VirtIOBlockValidation.IsValidCompletion(descriptorId, actualLength, minimumLength));
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[InlineData(2, false)]
	[InlineData(255, false)]
	public void OnlyAcceptsSuccessfulDeviceStatus(byte status, bool expected)
	{
		Assert.Equal(expected, VirtIOBlockValidation.IsSuccessfulStatus(status));
	}
}
