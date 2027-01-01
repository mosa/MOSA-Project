// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsSurfaceFastPathTests
{
	[Fact]
	public void OpaqueBlitCopiesClippedRowsAcrossDifferentStrides()
	{
		var source = new Surface(4, 2, 6);
		var destination = new Surface(3, 2, 5);
		source.Fill(0, 0, 4, 2, 0xFF123456);
		destination.Blit(source, 1, 0, 0, 0, 4, 2);

		Assert.True(source.IsOpaque);
		for (var y = 0; y < destination.Height; y++)
			for (var x = 0; x < destination.Width; x++)
				Assert.Equal(0xFF123456u, destination.GetPixel(x, y));
	}

	[Fact]
	public void StandardRgb888FormatReturnsChannelsWithoutScaling()
	{
		var format = new RgbPixelFormat(16, 8, 8, 8, 0, 8);
		Assert.Equal(0x00123456u, format.Convert(0xFF123456));
	}
}
