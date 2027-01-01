// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal.RISCV64;
using Xunit;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class GoldfishRtcMathTests
{
	[Fact]
	public void UnixEpoch_ConvertsToZeroTime()
	{
		Assert.True(GoldfishRtcMath.TryConvert(0, out var time));
		Assert.Equal(0, time.Second);
		Assert.Equal(0, time.Minute);
		Assert.Equal(0, time.Hour);
		Assert.Equal(1, time.Day);
		Assert.Equal(1, time.Month);
		Assert.Equal(1970, time.Year);
	}

	[Fact]
	public void KnownTimestamp_ConvertsCalendarFieldsAndDropsSubtickPrecision()
	{
		var expected = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
		var nanoseconds = (ulong)(expected.Ticks - DateTime.UnixEpoch.Ticks) * 100 + 99;
		Assert.True(GoldfishRtcMath.TryConvert(nanoseconds, out var time));
		Assert.Equal(5, time.Second);
		Assert.Equal(4, time.Minute);
		Assert.Equal(3, time.Hour);
		Assert.Equal(2, time.Day);
		Assert.Equal(1, time.Month);
		Assert.Equal(2026, time.Year);
	}

	[Fact]
	public void UlongNanosecondLimit_IsHandledWithoutOverflow()
	{
		const ulong lastWholeSecond = 18446744073UL;
		Assert.True(GoldfishRtcMath.TryConvert(lastWholeSecond * 1000000000UL, out var time));
		Assert.Equal(2554, time.Year);
		Assert.True(GoldfishRtcMath.TryConvert(ulong.MaxValue, out time));
		Assert.Equal(2554, time.Year);
		Assert.Equal(33, time.Second);
	}
}
