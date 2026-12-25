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

	[Theory]
	[InlineData(0x0000000000000000ul, 0)]
	[InlineData(0x8000000000000000ul, 0)]
	[InlineData(0x3FF8000000000000ul, 1)]
	[InlineData(0xBFF8000000000000ul, -1)]
	[InlineData(0x41DFFFFFFFC00000ul, 2147483647)]
	[InlineData(0x41E0000000000000ul, int.MaxValue)]
	[InlineData(0x41E0000000200000ul, int.MaxValue)]
	[InlineData(0xC1E0000000000000ul, int.MinValue)]
	[InlineData(0xC1E0000000200000ul, int.MinValue)]
	[InlineData(0x7FF0000000000000ul, int.MaxValue)]
	[InlineData(0xFFF0000000000000ul, int.MinValue)]
	[InlineData(0x7FF8000000000000ul, 0)]
	[InlineData(0xFFF8000000000000ul, 0)]
	[InlineData(0x7FF0000000000001ul, 0)]
	[InlineData(0xFFF123456789ABCDul, 0)]
	public void R8ToI4_SaturatesAndTruncates(ulong bits, int expected)
	{
		var value = BitConverter.Int64BitsToDouble(unchecked((long)bits));

		Assert.Equal(expected, Conversion.R8ToI4(value));
	}

	[Theory]
	[InlineData(0x3FC00000u, 1L)]
	[InlineData(0xBFC00000u, -1L)]
	[InlineData(0x7FC00000u, 0L)]
	[InlineData(0x7F800001u, 0L)]
	[InlineData(0xFFC12345u, 0L)]
	public void R4ToI8_MapsNaNToZeroAndTruncates(uint bits, long expected)
	{
		var value = BitConverter.Int32BitsToSingle(unchecked((int)bits));

		Assert.Equal(expected, Conversion.R4ToI8(value));
	}

	[Theory]
	[InlineData(0x3FF8000000000000ul, 1L)]
	[InlineData(0xBFF8000000000000ul, -1L)]
	[InlineData(0x7FF8000000000000ul, 0L)]
	[InlineData(0x7FF0000000000001ul, 0L)]
	[InlineData(0xFFF123456789ABCDul, 0L)]
	public void R8ToI8_MapsNaNToZeroAndTruncates(ulong bits, long expected)
	{
		var value = BitConverter.Int64BitsToDouble(unchecked((long)bits));

		Assert.Equal(expected, Conversion.R8ToI8(value));
	}

	[Theory]
	[InlineData(0x7FC00000u)]
	[InlineData(0x7F800001u)]
	[InlineData(0xFFC12345u)]
	public void R4ToUnsignedConversions_MapNaNToZero(uint bits)
	{
		var value = BitConverter.Int32BitsToSingle(unchecked((int)bits));

		Assert.Equal(0u, Conversion.R4ToU4(value));
		Assert.Equal(0ul, Conversion.R4ToU8(value));
	}

	[Theory]
	[InlineData(0x7FF8000000000000ul)]
	[InlineData(0x7FF0000000000001ul)]
	[InlineData(0xFFF123456789ABCDul)]
	public void R8ToUnsignedConversions_MapNaNToZero(ulong bits)
	{
		var value = BitConverter.Int64BitsToDouble(unchecked((long)bits));

		Assert.Equal(0u, Conversion.R8ToU4(value));
		Assert.Equal(0ul, Conversion.R8ToU8(value));
	}
}
