// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.FlowControl;

public static class DivideFaultTests
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Divide(int value, int divisor) => value / divisor;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static uint DivideUnsigned(uint value, uint divisor) => value / divisor;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Remainder(int value, int divisor) => value % divisor;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int ZeroDividendInCallee(int divisor) => 0 / divisor;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int ZeroRemainderInCallee(int divisor) => 0 % divisor;

	[MosaUnitTest(0)]
	[MosaUnitTest(2)]
	public static int DivideInTry(int divisor)
	{
		try
		{
			return 12 / divisor;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(2)]
	public static int DivideInCallee(int divisor)
	{
		try
		{
			return Divide(12, divisor);
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(2)]
	public static int ZeroDividendCrossFrame(int divisor)
	{
		try
		{
			return ZeroDividendInCallee(divisor);
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(2)]
	public static int ZeroRemainderCrossFrame(int divisor)
	{
		try
		{
			return ZeroRemainderInCallee(divisor);
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0u)]
	[MosaUnitTest(2u)]
	public static uint UnsignedDivideInCallee(uint divisor)
	{
		try
		{
			return DivideUnsigned(12, divisor);
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(5)]
	public static int RemainderInCallee(int divisor)
	{
		try
		{
			return Remainder(12, divisor);
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(-1)]
	[MosaUnitTest(2)]
	public static int OverflowInCallee(int divisor)
	{
		try
		{
			return Divide(int.MinValue, divisor);
		}
		catch (OverflowException)
		{
			return 123;
		}
	}

	[MosaUnitTest(int.MinValue)]
	[MosaUnitTest(-13)]
	[MosaUnitTest(0)]
	[MosaUnitTest(13)]
	public static int RemainderByNegativeOne32(int dividend)
	{
		try
		{
			return dividend % -1;
		}
		catch (OverflowException)
		{
			return 123;
		}
	}

	[MosaUnitTest(long.MinValue)]
	[MosaUnitTest(-13L)]
	[MosaUnitTest(0L)]
	[MosaUnitTest(13L)]
	public static long RemainderByNegativeOne64(long dividend)
	{
		try
		{
			return dividend % -1L;
		}
		catch (OverflowException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0u)]
	[MosaUnitTest(5u)]
	public static uint RemainderUnsigned32(uint divisor)
	{
		try
		{
			return 12u % divisor;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0L)]
	[MosaUnitTest(2L)]
	[MosaUnitTest(4294967296L)]
	public static long Divide64(long divisor)
	{
		try
		{
			return 12L / divisor;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0L)]
	[MosaUnitTest(5L)]
	public static long Remainder64(long divisor)
	{
		try
		{
			return 12L % divisor;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0UL)]
	[MosaUnitTest(2UL)]
	[MosaUnitTest(4294967296UL)]
	public static ulong DivideUnsigned64(ulong divisor)
	{
		try
		{
			return 12UL / divisor;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0UL)]
	[MosaUnitTest(5UL)]
	[MosaUnitTest(4294967296UL)]
	public static ulong RemainderUnsigned64(ulong divisor)
	{
		try
		{
			return 12UL % divisor;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(-1L)]
	[MosaUnitTest(2L)]
	public static long Overflow64(long divisor)
	{
		try
		{
			return long.MinValue / divisor;
		}
		catch (OverflowException)
		{
			return 123;
		}
	}

	[MosaUnitTest(5)]
	public static int KnownZero(int value)
	{
		try
		{
			return 12 / (value - value);
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(2)]
	public static int UnusedQuotient(int divisor)
	{
		try
		{
			_ = 12 / divisor;
			return 0;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(5)]
	public static int UnusedRemainder(int divisor)
	{
		try
		{
			_ = 12 % divisor;
			return 0;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(2)]
	public static int ZeroDividend(int divisor)
	{
		try
		{
			return 0 / divisor;
		}
		catch (DivideByZeroException)
		{
			return 123;
		}
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(2)]
	public static int FinallyAndLocal(int divisor)
	{
		var value = 17 + divisor;
		try
		{
			try
			{
				value += 12 / divisor;
			}
			finally
			{
				value += 23;
			}
		}
		catch (DivideByZeroException)
		{
			value += 100;
		}

		return value;
	}
}
