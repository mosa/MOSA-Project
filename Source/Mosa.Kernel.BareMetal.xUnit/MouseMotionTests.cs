// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ISA;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class MouseMotionTests
{
	[Theory]
	[InlineData(50u, 1, 100u, 51u)]
	[InlineData(50u, -1, 100u, 49u)]
	[InlineData(50u, 20, 100u, 70u)]
	[InlineData(50u, -20, 100u, 30u)]
	[InlineData(0u, -255, 100u, 0u)]
	[InlineData(98u, 255, 100u, 99u)]
	[InlineData(0u, 20, 0u, 0u)]
	[InlineData(0u, 20, 1u, 0u)]
	public void MotionIsUnscaledAndClippedToValidPixels(uint position, int delta, uint extent, uint expected)
	{
		Assert.Equal(expected, MouseMotion.Apply(position, delta, extent));
	}

	[Theory]
	[InlineData(0u, -1, 1, 1u)]
	[InlineData(99u, 1, -1, 98u)]
	public void EdgeClippingDoesNotDelayReversal(uint position, int outward, int inward, uint expected)
	{
		position = MouseMotion.Apply(position, outward, 100);

		Assert.Equal(expected, MouseMotion.Apply(position, inward, 100));
	}
}
