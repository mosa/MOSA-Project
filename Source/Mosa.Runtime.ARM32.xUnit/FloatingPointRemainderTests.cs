// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.ARM32.Math;
using Xunit;

namespace Mosa.Runtime.ARM32.xUnit;

public class FloatingPointRemainderTests
{
	[Fact]
	public void DoubleMatchesHostForFiniteBitPatterns()
	{
		var random = new Random(7301);

		for (var index = 0; index < 4000; index++)
		{
			var left = BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue));
			var right = BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue));
			var expected = left % right;
			var actual = FloatingPointRemainder.RemR8(left, right);

			if (double.IsNaN(expected))
				Assert.True(double.IsNaN(actual));
			else
				Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));
		}
	}

	[Fact]
	public void SingleMatchesHostForFiniteBitPatterns()
	{
		var random = new Random(7302);

		for (var index = 0; index < 4000; index++)
		{
			var left = BitConverter.Int32BitsToSingle((int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1));
			var right = BitConverter.Int32BitsToSingle((int)random.NextInt64(int.MinValue, (long)int.MaxValue + 1));
			var expected = left % right;
			var actual = FloatingPointRemainder.RemR4(left, right);

			if (float.IsNaN(expected))
				Assert.True(float.IsNaN(actual));
			else
				Assert.Equal(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual));
		}
	}
}
