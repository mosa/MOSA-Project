// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Compiler.Common.xUnit;

public class DivisionTwiddlingTests
{
	[Fact]
	public static void SignedMagic_3()
	{
		var (M, s) = DivisionTwiddling.GetMagicNumber(3);
		Assert.Equal(0x55555556u, M);
		Assert.Equal(0u, s);
	}

	[Fact]
	public static void SignedMagic_7()
	{
		var (M, s) = DivisionTwiddling.GetMagicNumber(7);
		Assert.Equal(0x92492493u, M);
		Assert.Equal(2u, s);
	}

	[Fact]
	public static void UnsignedMagic_3()
	{
		var (M, s, a) = DivisionTwiddling.GetMagicNumber(3u);
		Assert.Equal(0xAAAAAAABu, M);
		Assert.Equal(1u, s);
		Assert.False(a);
	}

	[Fact]
	public static void UnsignedMagic_7()
	{
		var (M, s, a) = DivisionTwiddling.GetMagicNumber(7u);
		Assert.Equal(0x24924925u, M);
		Assert.Equal(3u, s);
		Assert.True(a);
	}

	[Fact]
	public static void UnsignedMagic_13()
	{
		var (M, s, a) = DivisionTwiddling.GetMagicNumber(13u);
		Assert.Equal(1321528399u, M);
		Assert.Equal(2u, s);
		Assert.False(a);
	}

	[Fact]
	public static void UnsignedMagic64_MatchesDivisionAcrossRanges()
	{
		var random = new Random(12345);
		var divisors = new List<ulong> { 3, 7, 100, uint.MaxValue, (ulong)uint.MaxValue + 2, ulong.MaxValue };
		for (var divisor = 3UL; divisor < 1024; divisor++)
			if (!System.Numerics.BitOperations.IsPow2(divisor))
				divisors.Add(divisor);

		for (var index = 0; index < 1000; index++)
		{
			var divisor = (ulong)random.NextInt64() | 1;
			if (divisor > 1)
				divisors.Add(divisor);

			divisors.Add(divisor | (1UL << 63));
		}

		var sawAdd = false;
		var sawNoAdd = false;
		foreach (var divisor in divisors)
		{
			var (multiplier, shift, add) = DivisionTwiddling.GetMagicNumber(divisor);
			sawAdd |= add;
			sawNoAdd |= !add;
			var randomValue = (ulong)random.NextInt64() | ((ulong)random.Next(2) << 63);
			var values = new[] { 0UL, 1UL, divisor - 1, divisor, divisor + (divisor < ulong.MaxValue ? 1UL : 0UL), 62500000UL, uint.MaxValue, ulong.MaxValue / 2, ulong.MaxValue, randomValue };
			foreach (var value in values)
			{
				var high = (ulong)(((UInt128)value * multiplier) >> 64);
				var actual = add ? (((value - high) >> 1) + high) >> (int)(shift - 1) : high >> (int)shift;
				Assert.Equal(value / divisor, actual);
			}
		}

		Assert.True(sawAdd);
		Assert.True(sawNoAdd);
	}

	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(2UL)]
	[InlineData(1UL << 63)]
	public static void UnsignedMagic64_RejectsInvalidDivisors(ulong divisor)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => DivisionTwiddling.GetMagicNumber(divisor));
	}

	[Fact]
	public static void UnsignedMagic2_3()
	{
		var (M, s, a) = DivisionTwiddling.GetMagicNumber2(3u);
		Assert.Equal(0xAAAAAAABu, M);
		Assert.Equal(1u, s);
		Assert.False(a);
	}

	[Fact]
	public static void UnsignedMagic2_7()
	{
		var (M, s, a) = DivisionTwiddling.GetMagicNumber2(7u);
		Assert.Equal(0x24924925u, M);
		Assert.Equal(3u, s);
		Assert.True(a);
	}
}
