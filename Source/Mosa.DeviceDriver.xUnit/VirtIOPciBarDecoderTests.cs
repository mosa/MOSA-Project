// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOPciBarDecoderTests
{
	[Fact]
	public void DecodesIOAnd32BitMemoryWithoutTruncatingSizes()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set16(0x04, 0x0007);
		configuration.Set32(0x10, 0x0000C009);
		configuration.SetSizingMask(0x10, 0xFFFFFF01);
		configuration.Set32(0x14, 0x80000008);
		configuration.SetSizingMask(0x14, 0x80000008);

		var bars = VirtIOPciBarDecoder.Decode(configuration);

		Assert.Equal(VirtIOPciBarKind.IO, bars[0].Kind);
		Assert.Equal(0xC008ul, bars[0].Address);
		Assert.Equal(0x100ul, bars[0].Size);
		Assert.Equal(VirtIOPciBarKind.Memory32, bars[1].Kind);
		Assert.Equal(0x80000000ul, bars[1].Address);
		Assert.Equal(0x80000000ul, bars[1].Size);
		Assert.True(bars[1].Prefetchable);
		Assert.Equal(0xC009u, configuration.Get32(0x10));
		Assert.Equal(0x80000008u, configuration.Get32(0x14));
		Assert.Equal(0x0007u, configuration.Read16(0x04));
	}

	[Fact]
	public void Decodes16BitIoBar()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set32(0x10, 0x00003001);
		configuration.SetSizingMask(0x10, 0x0000FFC1);

		var bars = VirtIOPciBarDecoder.Decode(configuration);

		Assert.Equal(VirtIOPciBarKind.IO, bars[0].Kind);
		Assert.Equal(0x3000ul, bars[0].Address);
		Assert.Equal(0x40ul, bars[0].Size);
		Assert.Equal(0x00003001u, configuration.Get32(0x10));
	}

	[Theory]
	[InlineData(0x00013001u, 0x0000FFC1u)]
	[InlineData(0x00003001u, 0x0000FE81u)]
	[InlineData(0x00003001u, 0x00000001u)]
	public void RejectsInvalid16BitIoBars(uint address, uint mask)
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set32(0x10, address);
		configuration.SetSizingMask(0x10, mask);

		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(configuration));
		Assert.Equal(address, configuration.Get32(0x10));
	}

	[Fact]
	public void Decodes64BitMemoryAndSkipsUpperBar()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set32(0x10, 0x0000000C);
		configuration.Set32(0x14, 0x00000002);
		configuration.SetSizingMask(0x10, 0x00000000);
		configuration.SetSizingMask(0x14, 0xFFFFFFFF);
		configuration.Set32(0x18, 0x12345000);
		configuration.SetSizingMask(0x18, 0xFFFFF000);

		var bars = VirtIOPciBarDecoder.Decode(configuration);

		Assert.Equal(VirtIOPciBarKind.Memory64, bars[0].Kind);
		Assert.Equal(0x200000000ul, bars[0].Address);
		Assert.Equal(0x100000000ul, bars[0].Size);
		Assert.True(bars[0].Prefetchable);
		Assert.True(bars[1].IsUpper);
		Assert.Equal(0x12345000u, configuration.Get32(0x18));
		Assert.Equal(VirtIOPciBarKind.Memory32, bars[2].Kind);
		Assert.Equal(0x1000ul, bars[2].Size);
	}

	[Fact]
	public void UpperBarAddressMayBeAllOnes()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set32(0x10, 0x0000000C);
		configuration.Set32(0x14, uint.MaxValue);
		configuration.SetSizingMask(0x10, 0xFFFFF000);
		configuration.SetSizingMask(0x14, uint.MaxValue);

		var bars = VirtIOPciBarDecoder.Decode(configuration);

		Assert.Equal(0xFFFFFFFF00000000ul, bars[0].Address);
		Assert.Equal(0x1000ul, bars[0].Size);
	}

	[Fact]
	public void DecoderProbesOnlyBarsPresentInHeaderType()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x0E, 1);
		configuration.Set32(0x18, 0x12345678);
		configuration.Operations.Clear();

		VirtIOPciBarDecoder.Decode(configuration);

		Assert.DoesNotContain(configuration.Operations, operation => operation.StartsWith("w32:24:", StringComparison.Ordinal));
		Assert.Equal(0x12345678u, configuration.Get32(0x18));
	}

	[Fact]
	public void Decodes64BitBarsBelowAndAboveFourGiB()
	{
		var small = new FakeVirtIOPciConfigurationSpace();
		small.Set32(0x10, 0x0000000C);
		small.Set32(0x14, 0x00000001);
		small.SetSizingMask(0x10, 0xFFFFF000);
		small.SetSizingMask(0x14, uint.MaxValue);
		var smallBars = VirtIOPciBarDecoder.Decode(small);
		Assert.Equal(0x100000000ul, smallBars[0].Address);
		Assert.Equal(0x1000ul, smallBars[0].Size);

		var medium = new FakeVirtIOPciConfigurationSpace();
		medium.Set32(0x10, 0x0000000C);
		medium.Set32(0x14, 0x00000001);
		medium.SetSizingMask(0x10, 0);
		medium.SetSizingMask(0x14, 0xFFFFFFFE);
		var mediumBars = VirtIOPciBarDecoder.Decode(medium);
		Assert.Equal(0x200000000ul, mediumBars[0].Size);
	}

	[Fact]
	public void ImplementedZeroAddressBarIsPreservedAndProbeReadsFollowWrites()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set32(0x10, 0);
		configuration.SetSizingMask(0x10, 0xFFFFF000);
		configuration.Operations.Clear();

		var bars = VirtIOPciBarDecoder.Decode(configuration);

		Assert.NotNull(bars[0]);
		Assert.Equal(0ul, bars[0].Address);
		Assert.Equal(0x1000ul, bars[0].Size);
		var lastWrite = configuration.Operations.IndexOf("w32:36:FFFFFFFF");
		var firstSizingRead = configuration.Operations.FindIndex(lastWrite + 1, operation => operation.StartsWith("r32:", StringComparison.Ordinal));
		Assert.True(firstSizingRead > lastWrite, string.Join(", ", configuration.Operations));
		for (var index = 0; index < 6; index++)
		{
			var offset = 0x10u + (uint)index * 4;
			Assert.True(configuration.Operations.IndexOf($"w32:{offset}:FFFFFFFF") < firstSizingRead);
		}
	}

	[Fact]
	public void RestoresBarsAndCommandWhenProbingFails()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set16(0x04, 0x0003);
		configuration.Set32(0x10, 0x10000000);
		configuration.SetSizingMask(0x10, 0xFFFFF000);
		configuration.Set32(0x14, 0x20000000);
		configuration.SetSizingMask(0x14, 0xFFFFF000);
		configuration.ThrowOnWriteOffset = 0x14;
		configuration.ThrowOnWriteValue = 0xFFFFFFFF;

		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(configuration));

		Assert.Equal(0x10000000u, configuration.Get32(0x10));
		Assert.Equal(0x20000000u, configuration.Get32(0x14));
		Assert.Equal(0x0003u, configuration.Read16(0x04));
	}

	[Fact]
	public void RestorationAttemptsLaterBarsAndCommandAfterFailure()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set16(0x04, 0x0007);
		for (var index = 0; index < 6; index++)
		{
			var offset = 0x10u + (uint)index * 4;
			configuration.Set32(offset, 0x10000000u + (uint)index * 0x1000);
			configuration.SetSizingMask(offset, 0xFFFFF000);
		}
		configuration.ThrowOnWriteOffset = 0x10;
		configuration.ThrowOnWriteValue = 0x10000000;
		configuration.ThrowOnlyOnceOnWrite = true;

		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(configuration));

		for (var index = 1; index < 6; index++)
			Assert.Equal(0x10000000u + (uint)index * 0x1000, configuration.Get32(0x10u + (uint)index * 4));
		Assert.Equal(0x0007u, configuration.Read16(0x04));
	}

	[Fact]
	public void RejectsNonContiguousMaskAndIOAddressOverflow()
	{
		var nonContiguous = new FakeVirtIOPciConfigurationSpace();
		nonContiguous.Set32(0x10, 0x10000000);
		nonContiguous.SetSizingMask(0x10, 0xFFFFF500);
		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(nonContiguous));

		var overflow = new FakeVirtIOPciConfigurationSpace();
		overflow.Set32(0x10, 0xFFFFF001);
		overflow.SetSizingMask(0x10, 0xFFFFE001);
		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(overflow));
	}

	[Fact]
	public void BarMetadataRejectsZeroSizeAndAddressOverflow()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new VirtIOPciBar(VirtIOPciBarKind.Memory32, 0x1000, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VirtIOPciBar(VirtIOPciBarKind.IO, 0x100000000, 0x1000));
		Assert.Throws<ArgumentOutOfRangeException>(() => new VirtIOPciBar(VirtIOPciBarKind.Memory32, 0xFFFFFFF0, 0x20));
	}

	[Fact]
	public void RejectsAllOnesRawSizingMasks()
	{
		var memory32 = new FakeVirtIOPciConfigurationSpace();
		memory32.Set32(0x10, 0x10000000);
		memory32.SetSizingMask(0x10, uint.MaxValue);
		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(memory32));

		var memory64 = new FakeVirtIOPciConfigurationSpace();
		memory64.Set32(0x10, 0x0000000C);
		memory64.Set32(0x14, 1);
		memory64.SetSizingMask(0x10, uint.MaxValue);
		memory64.SetSizingMask(0x14, uint.MaxValue);
		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(memory64));
	}

	[Fact]
	public void RejectsReservedMemoryTypeAndInvalidMask()
	{
		var reserved = new FakeVirtIOPciConfigurationSpace();
		reserved.Set32(0x10, 0x10000006);
		reserved.SetSizingMask(0x10, 0xFFFFF000);
		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(reserved));
		Assert.Equal(0x10000006u, reserved.Get32(0x10));

		var invalid = new FakeVirtIOPciConfigurationSpace();
		invalid.Set32(0x10, 0x10000000);
		invalid.SetSizingMask(0x10, 0);
		Assert.Throws<InvalidOperationException>(() => VirtIOPciBarDecoder.Decode(invalid));
		Assert.Equal(0x10000000u, invalid.Get32(0x10));
	}
}
