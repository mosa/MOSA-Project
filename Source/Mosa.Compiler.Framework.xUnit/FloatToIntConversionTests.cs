// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Math;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class FloatToIntConversionTests
{
	[Theory]
	[InlineData(0x00000000u, 0)]
	[InlineData(0x80000000u, 0)]
	[InlineData(0x00000001u, 0)]
	[InlineData(0x3FC00000u, 1)]
	[InlineData(0xBFC00000u, -1)]
	[InlineData(0x4EFFFFFFu, 2147483520)]
	[InlineData(0x4F000000u, int.MaxValue)]
	[InlineData(0x4F000001u, int.MaxValue)]
	[InlineData(0xCEFFFFFFu, -2147483520)]
	[InlineData(0xCF000000u, int.MinValue)]
	[InlineData(0xCF000001u, int.MinValue)]
	[InlineData(0x7F800000u, int.MaxValue)]
	[InlineData(0xFF800000u, int.MinValue)]
	[InlineData(0x7FC00000u, 0)]
	[InlineData(0xFFC00000u, 0)]
	[InlineData(0x7F800001u, 0)]
	[InlineData(0xFF812345u, 0)]
	public void R4ToI4_SaturatesAndTruncates(uint bits, int expected)
	{
		var value = BitConverter.Int32BitsToSingle(unchecked((int)bits));

		Assert.Equal(expected, Conversion.R4ToI4(value));
	}
}
