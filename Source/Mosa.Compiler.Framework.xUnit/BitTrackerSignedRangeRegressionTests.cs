// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Analysis;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class BitTrackerSignedRangeRegressionTests
{
	[Theory]
	[InlineData(true, false, false)]
	[InlineData(true, false, true)]
	[InlineData(true, true, false)]
	[InlineData(true, true, true)]
	[InlineData(false, false, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, false)]
	[InlineData(false, true, true)]
	public void SignCrossingRangeKeepsOverflowUncertain(bool is32, bool subtract, bool crossingFirst)
	{
		var signBit = is32 ? 1UL << 31 : 1UL << 63;
		var mask = is32 ? uint.MaxValue : ulong.MaxValue;

		foreach (var wide in new[] { false, true })
		{
			foreach (var negativeOverflow in new[] { false, true })
			{
				var crossing = new BitValue(is32)
					.NarrowMin(wide ? 0 : signBit - 2)
					.NarrowMax(wide ? mask : signBit + 1);
				var constant = subtract && !crossingFirst
					? (negativeOverflow ? signBit : signBit - 1)
					: (negativeOverflow == subtract ? 1UL : mask);
				var other = new BitValue(is32, constant);
				var result = new BitValue(is32);
				var overflow = new BitValue(is32);
				var left = crossingFirst ? crossing : other;
				var right = crossingFirst ? other : crossing;

				if (subtract)
				{
					if (is32)
						BitTrackerOperations.SubOverflowOut32(result, overflow, left, right);
					else
						BitTrackerOperations.SubOverflowOut64(result, overflow, left, right);
				}
				else if (is32)
				{
					BitTrackerOperations.AddOverflowOut32(result, overflow, left, right);
				}
				else
				{
					BitTrackerOperations.AddOverflowOut64(result, overflow, left, right);
				}

				Assert.Equal(0UL, overflow.MinValue);
				Assert.Equal(1UL, overflow.MaxValue);
			}
		}
	}

	[Fact]
	public void Signed64DivisionOverflowDoesNotResolveResult()
	{
		var result = new BitValue(false);
		var dividend = new BitValue(false, unchecked((ulong)long.MinValue));
		var divisor = new BitValue(false, unchecked((ulong)-1L));

		BitTrackerOperations.DivSigned64(result, dividend, divisor);

		Assert.False(result.IsResolved);
		Assert.False(result.IsStable);
		Assert.Equal(0UL, result.MinValue);
		Assert.Equal(ulong.MaxValue, result.MaxValue);
	}

	[Fact]
	public void Signed64DivisionAdjacentNonOverflowStillFolds()
	{
		var result = new BitValue(false);
		var dividend = new BitValue(false, unchecked((ulong)long.MinValue));
		var divisor = new BitValue(false, unchecked((ulong)-2L));

		BitTrackerOperations.DivSigned64(result, dividend, divisor);

		Assert.Equal(1UL << 62, result.MinValue);
		Assert.Equal(result.MinValue, result.MaxValue);
	}
}
