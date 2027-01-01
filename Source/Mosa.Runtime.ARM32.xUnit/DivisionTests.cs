// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Math;
using Xunit;

namespace Mosa.Runtime.ARM32.xUnit;

public class DivisionTests
{
	[Fact]
	public void Signed64DivisionAndRemainderMatchHostAtBoundaries()
	{
		long[] dividends = [long.MinValue, long.MinValue + 1, -0x100000000, -0xffffffff, -0x80000000, -1, 0, 1, 0x7fffffff, 0xffffffff, 0x100000000, long.MaxValue];
		long[] divisors = [long.MinValue, -0x100000000, -0xffffffff, -0x80000000, -65537, -2, -1, 1, 2, 65537, 0x7fffffff, 0xffffffff, 0x100000000, long.MaxValue];

		foreach (var dividend in dividends)
		{
			foreach (var divisor in divisors)
			{
				if (dividend == long.MinValue && divisor == -1)
				{
					Assert.Throws<OverflowException>(() => Division.sdiv64(dividend, divisor));
					Assert.Throws<OverflowException>(() => Division.smod64(dividend, divisor));
					continue;
				}

				Assert.Equal(dividend / divisor, Division.sdiv64(dividend, divisor));
				Assert.Equal(dividend % divisor, Division.smod64(dividend, divisor));
			}
		}

		Assert.Throws<DivideByZeroException>(() => Division.sdiv64(1, 0));
		Assert.Throws<DivideByZeroException>(() => Division.smod64(1, 0));
	}

	[Fact]
	public void Unsigned64DivisionAndRemainderMatchHostAtBoundaries()
	{
		ulong[] dividends = [0, 1, 0x7fffffff, 0x80000000, 0xffffffff, 0x100000000, 0x8000000000000000, ulong.MaxValue];
		ulong[] divisors = [1, 2, 3, 0x7fffffff, 0x80000000, 0xffffffff, 0x100000000, 0x8000000000000000, ulong.MaxValue];

		foreach (var dividend in dividends)
		{
			foreach (var divisor in divisors)
			{
				Assert.Equal(dividend / divisor, Division.udiv64(dividend, divisor));
				Assert.Equal(dividend % divisor, Division.umod64(dividend, divisor));
			}
		}

		Assert.Throws<DivideByZeroException>(() => Division.udiv64(1, 0));
		Assert.Throws<DivideByZeroException>(() => Division.umod64(1, 0));
	}

	[Fact]
	public void DivisionBy32BitMagnitudeMatchesHostForRandom64BitValues()
	{
		var random = new Random(0x3421);
		var bytes = new byte[8];

		for (var i = 0; i < 20000; i++)
		{
			random.NextBytes(bytes);
			var dividend = BitConverter.ToUInt64(bytes);
			var divisor = (uint)random.NextInt64(1, (long)uint.MaxValue + 1);
			var signedDividend = unchecked((long)dividend);
			var signedDivisor = (i & 1) == 0 ? (long)divisor : -(long)divisor;

			Assert.Equal(dividend / divisor, Division.udiv64(dividend, divisor));
			Assert.Equal(dividend % divisor, Division.umod64(dividend, divisor));
			Assert.Equal(signedDividend / signedDivisor, Division.sdiv64(signedDividend, signedDivisor));
			Assert.Equal(signedDividend % signedDivisor, Division.smod64(signedDividend, signedDivisor));
		}
	}
}
