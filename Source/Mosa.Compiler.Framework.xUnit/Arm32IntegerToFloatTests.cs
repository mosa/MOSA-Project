// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.ARM32.Math;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class Arm32IntegerToFloatTests
{
	[Theory]
	[InlineData(0L)]
	[InlineData(-1L)]
	[InlineData(long.MinValue)]
	[InlineData(long.MaxValue)]
	[InlineData(16777217L)]
	[InlineData(18014399583223809L)]
	[InlineData(-18014399583223809L)]
	public void Signed64ToSingleMatchesRuntime(long value)
	{
		Assert.Equal(BitConverter.SingleToInt32Bits((float)value), BitConverter.SingleToInt32Bits(FloatingPoint.I64ToR4(value)));
	}

	[Fact]
	public void Signed64ToSingleMatchesRuntimeForRoundingBoundaries()
	{
		for (var exponent = 24; exponent < 63; exponent++)
		{
			var half = 1L << (exponent - 24);
			var midpoint = (1L << exponent) + half;
			for (var delta = -1; delta <= 1; delta++)
			{
				var value = midpoint + delta;
				Assert.Equal(BitConverter.SingleToInt32Bits((float)value), BitConverter.SingleToInt32Bits(FloatingPoint.I64ToR4(value)));
				Assert.Equal(BitConverter.SingleToInt32Bits((float)-value), BitConverter.SingleToInt32Bits(FloatingPoint.I64ToR4(-value)));
			}
		}
	}
}
