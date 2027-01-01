// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows;
using Mosa.Windows.Graphics;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class HorizontalGradientCacheTests
{
	[Theory]
	[InlineData(false, false, 1)]
	[InlineData(true, false, 2)]
	[InlineData(true, false, 9)]
	[InlineData(false, true, 9)]
	[InlineData(true, true, 9)]
	public void CachedHorizontalRowsMatchIndividualSampling(bool dither, bool reverse, int height)
	{
		var actual = new Surface(11, height + 3, 15);
		var expected = new Surface(11, height + 3, 11);
		actual.Fill(0, 0, 11, height + 3, 0xFF102030);
		expected.Fill(0, 0, 11, height + 3, 0xFF102030);
		var gradient = new LinearGradient(new[]
		{
			new GradientStop(0, 0x80802010),
			new GradientStop(32768, 0xFF004480),
			new GradientStop(65536, 0xFFABCDEF)
		});
		var start = reverse ? 9 : 1;
		var end = reverse ? 1 : 9;
		gradient.Fill(actual, -2, 1, 12, height, start, 0, end, 0, dither);
		for (var y = 1; y < height + 1; y++)
			for (var x = 0; x < 10; x++)
			{
				var position = Math.Clamp((x - start) * 8192 * (reverse ? -1 : 1), 0, 65536);
				var color = dither ? gradient.SampleDithered(position, x, y) : gradient.Sample(position);
				expected.BlendFill(x, y, 1, 1, color);
			}
		for (var y = 0; y < actual.Height; y++)
			for (var x = 0; x < actual.Width; x++)
				Assert.Equal(expected.GetPixel(x, y), actual.GetPixel(x, y));
	}
}
