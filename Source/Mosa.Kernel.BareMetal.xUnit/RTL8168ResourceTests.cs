// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.Realtek;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class RTL8168ResourceTests
{
	[Fact]
	public void SelectsTheDocumentedMemoryBarWithoutConfusingCompactedResourceIndexes()
	{
		Assert.True(RTL8168Resources.TrySelectRegisterBar(
			new[] { false, true, true, false, false, false },
			new[] { 0x100u, 0x1000u, 0x100u, 0u, 0u, 0u }, out var barIndex, out var memoryRegionIndex));
		Assert.Equal(2, barIndex);
		Assert.Equal(1, memoryRegionIndex);
	}

	[Theory]
	[InlineData(new[] { false, true, false, false, false, false }, new[] { 0x100u, 0x1000u, 0u, 0u, 0u, 0u })]
	[InlineData(new[] { false, true, true, false, false, false }, new[] { 0x100u, 0x1000u, 0x80u, 0u, 0u, 0u })]
	public void RejectsMissingOrUndersizedRegisterBar(bool[] memoryBars, uint[] barSizes)
	{
		Assert.False(RTL8168Resources.TrySelectRegisterBar(memoryBars, barSizes, out var barIndex, out var memoryRegionIndex));
		Assert.Equal(-1, barIndex);
		Assert.Equal(-1, memoryRegionIndex);
	}

	[Theory]
	[InlineData(0x00001000u, 0x100u, 0x00001000u, 0x1000u, 0u)]
	[InlineData(0x00001F80u, 0x100u, 0x00001000u, 0x2000u, 0xF80u)]
	public void MapsPageAlignedWindowContainingRegisters(uint barAddress, uint barSize, uint expectedAddress, uint expectedSize, uint expectedOffset)
	{
		Assert.True(RTL8168Resources.TryGetRegisterMappingWindow(barAddress, barSize, out var mappingAddress, out var mappingSize, out var registerOffset));
		Assert.Equal(expectedAddress, mappingAddress);
		Assert.Equal(expectedSize, mappingSize);
		Assert.Equal(expectedOffset, registerOffset);
	}

	[Theory]
	[InlineData(0u, 0x100u)]
	[InlineData(0x1000u, 0xFFu)]
	[InlineData(0xFFFFFF80u, 0x100u)]
	public void RejectsInvalidRegisterWindow(uint barAddress, uint barSize)
	{
		Assert.False(RTL8168Resources.TryGetRegisterMappingWindow(barAddress, barSize, out var mappingAddress, out var mappingSize, out var registerOffset));
		Assert.Equal(0u, mappingAddress);
		Assert.Equal(0u, mappingSize);
		Assert.Equal(0u, registerOffset);
	}
}
