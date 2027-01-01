// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class BootClockMathTests
{
	[Theory]
	[InlineData(0UL, 10000000UL, 0UL)]
	[InlineData(999999UL, 10000000UL, 0UL)]
	[InlineData(1000000UL, 10000000UL, 1UL)]
	[InlineData(32000000UL, 10000000UL, 32UL)]
	[InlineData(4294967296UL, 10000000UL, 4294UL)]
	[InlineData(864000000000UL, 10000000UL, 864000UL)]
	[InlineData(ulong.MaxValue, 10000000UL, 18446744073709UL)]
	public void ConvertsToTenthsWithout32BitWrapOrMultiplicationOverflow(ulong ticks, ulong frequency, ulong expected)
	{
		Assert.Equal(expected, BootClockMath.ToTenths(ticks, frequency));
	}

	[Fact]
	public void InvalidFrequencyIsRejected()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => BootClockMath.ToTenths(0, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => BootClockMath.ToTenths(0, 1000000000000001UL));
	}
}
