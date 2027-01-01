// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Graphics;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class FrameBuffer32Tests
{
	private const ulong DestinationAddress = 0x7D000100;
	private const ulong SourceAddress = 0x7D001000;
	private const uint Width = 4;
	private const uint Height = 3;
	private const uint Sentinel = 0xA5A5A5A5;

	[Theory]
	[InlineData(4u, 0u)]
	[InlineData(5u, 0u)]
	[InlineData(0u, 3u)]
	[InlineData(0u, 4u)]
	[InlineData(5u, 4u)]
	public void NonAlphaDrawBufferOutsideDestinationDoesNotWrite(uint x, uint y)
	{
		var destination = CreateDestination();
		var source = CreateSource();

		destination.DrawBuffer(source, x, y, false);

		AssertDestination((column, row) => Sentinel);
	}

	[Theory]
	[InlineData(3u, 0u)]
	[InlineData(0u, 2u)]
	[InlineData(3u, 2u)]
	[InlineData(0u, 0u)]
	public void NonAlphaDrawBufferClipsAtDestinationEdges(uint x, uint y)
	{
		var destination = CreateDestination();
		var source = CreateSource();

		destination.DrawBuffer(source, x, y, false);

		AssertDestination((column, row) => column >= x && row >= y && column - x < 3 && row - y < 2
			? SourcePixel(column - x, row - y)
			: Sentinel);
	}

	private static FrameBuffer32 CreateDestination()
	{
		for (var index = 0u; index < 32; index++)
			HostMemory.Write32(DestinationAddress - 16 + index * 4, Sentinel);

		return new FrameBuffer32(new ConstrainedPointer(new Pointer(DestinationAddress), Width * Height * 4), Width, Height, (x, y) => (y * Width + x) * 4);
	}

	private static FrameBuffer32 CreateSource()
	{
		for (var row = 0u; row < 2; row++)
			for (var column = 0u; column < 3; column++)
				HostMemory.Write32(SourceAddress + (row * 3 + column) * 4, SourcePixel(column, row));

		return new FrameBuffer32(new ConstrainedPointer(new Pointer(SourceAddress), 3 * 2 * 4), 3, 2, (x, y) => (y * 3 + x) * 4);
	}

	private static uint SourcePixel(uint x, uint y) => 0x10203040u + y * 3 + x;

	private static void AssertDestination(System.Func<uint, uint, uint> expectedPixel)
	{
		for (var index = 0u; index < 32; index++)
		{
			var expected = index >= 4 && index < 4 + Width * Height
				? expectedPixel((index - 4) % Width, (index - 4) / Width)
				: Sentinel;
			Assert.Equal(expected, HostMemory.Read32(DestinationAddress - 16 + index * 4));
		}
	}
}
