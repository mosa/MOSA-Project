// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsNovaBitmapTests
{
	[Theory]
	[InlineData(4, 4, 280, 0)]
	[InlineData(8, 2, 0, 200)]
	[InlineData(16, 9, 0, 0)]
	[InlineData(1, 1, 280, 0)]
	public void ValidatesAndScalesNovaBitmapToCoverScreen(int width, int height, int sourceX, int sourceY)
	{
		var data = new byte[54 + 1280 * 720 * 3];
		data[0] = (byte)'B';
		data[1] = (byte)'M';
		data[10] = 54;
		data[14] = 40;
		data[19] = 5;
		data[22] = 0xD0;
		data[23] = 2;
		data[26] = 1;
		data[28] = 24;
		var first = 54 + (719 - sourceY) * 1280 * 3 + sourceX * 3;
		data[first] = 0x11;
		data[first + 1] = 0x22;
		data[first + 2] = 0x33;
		var middle = 54 + 359 * 1280 * 3 + 640 * 3;
		data[middle] = 0x44;
		data[middle + 1] = 0x55;
		data[middle + 2] = 0x66;
		Assert.True(NovaBitmap.TryCreate(data, out var bitmap, out var truncated));
		Assert.False(truncated);
		var surface = new Surface(width, height, width);
		surface.Fill(0, 0, width, height, 0xFFFF00FF);
		bitmap.DrawTo(surface);
		Assert.Equal(0xFF332211u, surface.GetPixel(0, 0));
		for (var y = 0; y < height; y++)
			for (var x = 0; x < width; x++)
				Assert.NotEqual(0xFFFF00FFu, surface.GetPixel(x, y));
		if (width == 4 && height == 4)
			Assert.Equal(0xFF665544u, surface.GetPixel(2, 2));
	}

	[Fact]
	public void RejectsMalformedAndTruncatedBitmap()
	{
		Assert.False(NovaBitmap.TryCreate(new byte[54], out _, out var truncated));
		Assert.False(truncated);
		var header = new byte[54];
		header[0] = (byte)'B';
		header[1] = (byte)'M';
		header[10] = 54;
		header[14] = 40;
		header[19] = 5;
		header[22] = 0xD0;
		header[23] = 2;
		header[26] = 1;
		header[28] = 24;
		Assert.False(NovaBitmap.TryCreate(header, out _, out truncated));
		Assert.True(truncated);
	}
}
