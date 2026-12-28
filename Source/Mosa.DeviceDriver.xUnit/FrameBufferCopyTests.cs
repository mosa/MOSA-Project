// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Graphics;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class FrameBufferCopyTests
{
	private const ulong DestinationAddress = 0x7D100100;
	private const ulong SourceAddress = 0x7D101000;
	private const byte Sentinel = 0xA5;

	[Theory]
	[InlineData(16u, 8u)]
	[InlineData(8u, 16u)]
	public void MismatchedSizesThrowWithoutWriting(uint destinationSize, uint sourceSize)
	{
		var destination = CreateBuffer(DestinationAddress, destinationSize);
		var source = CreateBuffer(SourceAddress, sourceSize);
		InitializeMemory();

		var exception = Assert.Throws<ArgumentException>(() => destination.CopyFrameBuffer(source));

		Assert.Equal("source", exception.ParamName);
		for (var index = 0u; index < 32; index++)
			Assert.Equal(Sentinel, HostMemory.Read8(DestinationAddress - 8 + index));
	}

	[Fact]
	public void MatchingSizesCopyAllBytesAndPreserveBoundaries()
	{
		var destination = CreateBuffer(DestinationAddress, 16);
		var source = CreateBuffer(SourceAddress, 16);
		InitializeMemory();

		destination.CopyFrameBuffer(source);

		for (var index = 0u; index < 32; index++)
		{
			var expected = index >= 8 && index < 24 ? (byte)(index - 8) : Sentinel;
			Assert.Equal(expected, HostMemory.Read8(DestinationAddress - 8 + index));
		}
	}

	[Fact]
	public void MismatchedSizesReleaseBothLeases()
	{
		var destinationLease = new TrackingLease();
		var sourceLease = new TrackingLease();
		var destination = new FrameBuffer32(new ConstrainedPointer(new Pointer(DestinationAddress), 16), 4, 1, (x, y) => x * 4, () => destinationLease);
		var source = new FrameBuffer32(new ConstrainedPointer(new Pointer(SourceAddress), 8), 2, 1, (x, y) => x * 4, () => sourceLease);

		Assert.Throws<ArgumentException>(() => destination.CopyFrameBuffer(source));

		Assert.Equal(1, destinationLease.DisposeCount);
		Assert.Equal(1, sourceLease.DisposeCount);
	}

	private static FrameBuffer32 CreateBuffer(ulong address, uint size)
		=> new FrameBuffer32(new ConstrainedPointer(new Pointer(address), size), size / 4, 1, (x, y) => x * 4);

	private sealed class TrackingLease : IDisposable
	{
		public int DisposeCount { get; private set; }

		public void Dispose() => DisposeCount++;
	}

	private static void InitializeMemory()
	{
		for (var index = 0u; index < 32; index++)
		{
			HostMemory.Write8(DestinationAddress - 8 + index, Sentinel);
			HostMemory.Write8(SourceAddress + index, (byte)index);
		}
	}
}
