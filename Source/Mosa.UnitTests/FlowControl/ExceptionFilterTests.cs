// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.FlowControl;

public static class ExceptionFilterTests
{
	[MosaUnitTest]
	public static int ThrowFilter()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (value == 1)
		{
			value += 2;
		}

		return value;
	}

	[MosaUnitTest]
	public static int FalseFilter()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (value == 2)
		{
			value = 10;
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}

		return value;
	}

	[MosaUnitTest]
	public static int FilterOrder()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (value == 2)
		{
			value = 10;
		}
		catch (InvalidOperationException) when (value == 1)
		{
			value += 2;
		}

		return value;
	}

	[MosaUnitTest]
	public static int FilterWithFinally()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value += 2;
			}
		}
		catch (InvalidOperationException) when (value == 1)
		{
			value = 10;
		}
		catch (InvalidOperationException)
		{
			value += 4;
		}

		return value;
	}

	[MosaUnitTest]
	public static int CrossFrameFilter()
	{
		var value = 1;

		try
		{
			ThrowWithFinally(ref value);
		}
		catch (InvalidOperationException) when (value == 1)
		{
			value = 10;
		}
		catch (InvalidOperationException)
		{
			value += 4;
		}

		return value;
	}

	[MosaUnitTest]
	public static int CrossFrameAcceptedFilter()
	{
		var value = 1;

		try
		{
			ThrowWithFinally(ref value);
		}
		catch (InvalidOperationException) when (value == 1)
		{
			value += 4;
		}

		return value;
	}

	private static void ThrowWithFinally(ref int value)
	{
		try
		{
			throw new InvalidOperationException();
		}
		finally
		{
			value += 2;
		}
	}

	[MosaUnitTest]
	public static int FaultException()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value += 2;
			}
		}
		catch (InvalidOperationException)
		{
			value += 4;
		}

		return value;
	}

	[MosaUnitTest]
	public static int FaultNormalLeave()
	{
		var value = 1;

		try
		{
			value += 2;
		}
		finally
		{
			value += 4;
		}

		return value;
	}

	[MosaUnitTest]
	public static int RepeatedFiltersAndCleanup()
	{
		var value = 0;

		for (var iteration = 0; iteration < 3; iteration++)
		{
			try
			{
				ThrowWithFinally(ref value);
			}
			catch (InvalidOperationException) when (value == iteration * 5)
			{
				value += 3;
			}
			catch (InvalidOperationException)
			{
				value = -1;
			}
		}

		return value;
	}

	[MosaUnitTest]
	public static int FilterChecksExceptionType()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (ArgumentException) when (value == 1)
		{
			value = 20;
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ThrowFromFilter()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (ThrowFromFilterBody())
		{
			value = 20;
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}

		return value;
	}

	private static bool ThrowFromFilterBody()
	{
		throw new ArgumentException();
	}

	[MosaUnitTest]
	public static int DirectThrowFromFilter()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (ThrowDirectlyFromFilter())
		{
			value = 20;
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}

		return value;
	}

	private static bool ThrowDirectlyFromFilter()
	{
		try
		{
			throw new ArgumentException();
		}
		catch (ArgumentException)
		{
			throw new InvalidOperationException();
		}
	}

	[MosaUnitTest]
	public static int CatchInsideFilterHelper()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (CatchInsideFilterHelperBody())
		{
			value += 2;
		}

		return value;
	}

	private static bool CatchInsideFilterHelperBody()
	{
		try
		{
			throw new ArgumentException();
		}
		catch (ArgumentException)
		{
			return true;
		}
	}

	[MosaUnitTest]
	public static int CleanupInsideThrowingFilter()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (CleanupInsideThrowingFilterBody(ref value))
		{
			value = 20;
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}

		return value;
	}

	private static bool CleanupInsideThrowingFilterBody(ref int value)
	{
		try
		{
			throw new ArgumentException();
		}
		finally
		{
			value += 4;
		}
	}

	[MosaUnitTest]
	public static int FilterWithInlinedHelper()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (InlinedFilterIdentity(value) == 1)
		{
			value += 4;
		}

		return value;
	}

	private static int InlinedFilterIdentity(int value) => value;

	[MosaUnitTest]
	public static int MultiPathFilterSharedReturn()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (value != 0 && value == 1)
		{
			value += 2;
		}

		return value;
	}

	[MosaUnitTest]
	public static int NestedFilterOrdering()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			catch (InvalidOperationException) when (value == 2)
			{
				value = 20;
			}
			catch (InvalidOperationException)
			{
				value += 4;
			}
			finally
			{
				value += 2;
			}
		}
		catch (InvalidOperationException) when (value == 3)
		{
			value += 4;
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MosaUnitTest]
	public static int FilterWithNestedCalls()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (NestedCallFilter(value))
		{
			value += 4;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static bool NestedCallFilter(int value)
	{
		var first = NestedCallIdentity(value);
		var second = NestedCallIdentity(first + 1);
		return NestedCallIdentity(second) == 2;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int NestedCallIdentity(int value) => value;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int NestedCallDepth(int depth, int value)
	{
		return depth == 0 ? value : NestedCallDepth(depth - 1, value);
	}

	[MosaUnitTest]
	public static int FaultWithNestedCalls()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value = NestedCallCleanup(value);
			}
		}
		catch (InvalidOperationException)
		{
			value += 4;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int NestedCallCleanup(int value)
	{
		var first = NestedCallIdentity(value + 1);
		var second = NestedCallIdentity(first + 1);
		return NestedCallIdentity(second);
	}

	[MosaUnitTest]
	public static int NestedCleanupOrder()
	{
		var value = 0;

		try
		{
			try
			{
				try
				{
					throw new InvalidOperationException();
				}
				finally
				{
					value = value * 10 + 1;
				}
			}
			finally
			{
				value = value * 10 + 2;
			}
		}
		catch (InvalidOperationException)
		{
			value = value * 10 + 3;
		}

		return value;
	}

	[MosaUnitTest]
	public static int FinallyReplacementException()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value += 2;
				throw new ArgumentException();
			}
		}
		catch (ArgumentException)
		{
			value += 4;
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MosaUnitTest]
	public static int FinallyReplacementFromHelper()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value += 2;
				ThrowReplacement();
			}
		}
		catch (ArgumentException)
		{
			value += 4;
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ThrowReplacement() => throw new ArgumentException();

	[MosaUnitTest]
	public static int FaultReplacementException()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value += 2;
				throw new ArgumentException();
			}
		}
		catch (ArgumentException)
		{
			value += 4;
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ReplacementRunsOuterCleanup()
	{
		var value = 0;

		try
		{
			try
			{
				try
				{
					throw new InvalidOperationException();
				}
				finally
				{
					value = value * 10 + 1;
					throw new ArgumentException();
				}
			}
			finally
			{
				value = value * 10 + 2;
			}
		}
		catch (ArgumentException)
		{
			value = value * 10 + 3;
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ReplacementCaughtInsideFinally()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				try
				{
					value += 2;
					throw new ArgumentException();
				}
				catch (ArgumentException)
				{
					value += 4;
				}
			}
		}
		catch (InvalidOperationException)
		{
			value += 8;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ReplacementCaughtInsideFinallyFromHelper()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				try
				{
					value += 2;
					ThrowReplacement();
				}
				catch (ArgumentException)
				{
					value += 4;
				}
			}
		}
		catch (InvalidOperationException)
		{
			value += 8;
		}

		return value;
	}

	[MosaUnitTest]
	public static int HelperCatchInsideActiveFinally()
	{
		var value = 0;

		try
		{
			HelperCatchCleanupOwner(ref value);
		}
		catch (InvalidOperationException)
		{
			value = value * 10 + 3;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void HelperCatchCleanupOwner(ref int value)
	{
		try
		{
			throw new InvalidOperationException();
		}
		finally
		{
			value = value * 10 + 1;
			HelperCatchInsideActiveFinallyBody();
			value = value * 10 + 2;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void HelperCatchInsideActiveFinallyBody()
	{
		try
		{
			ThrowReplacement();
		}
		catch (ArgumentException)
		{
			return;
		}
	}

	[MosaUnitTest]
	public static int LocalCatchCallInsideActiveFinally() => LocalCatchCallInsideActiveFinallyDepth(32);

	[MosaUnitTest]
	public static int LocalCatchNoCallInsideActiveFinally() => LocalCatchCallInsideActiveFinallyDepth(0);

	[MosaUnitTest]
	public static int LocalCatchCallInsideActiveFinallyDepth1() => LocalCatchCallInsideActiveFinallyDepth(1);

	private static int LocalCatchCallInsideActiveFinallyDepth(int depth)
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				try
				{
					value += 2;
					ThrowReplacement();
				}
				catch (ArgumentException)
				{
					value += NestedCallDepth(depth, 4);
				}
			}
		}
		catch (InvalidOperationException)
		{
			value += 8;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ReplacementAfterCompletedInnerCleanup()
	{
		var value = 0;

		try
		{
			try
			{
				try
				{
					throw new InvalidOperationException();
				}
				finally
				{
					value = value * 10 + 1;
				}
			}
			finally
			{
				value = value * 10 + 2;
				throw new ArgumentException();
			}
		}
		catch (ArgumentException)
		{
			value = value * 10 + 3;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ReplacementAfterCompletedInnerCleanupFromHelper()
	{
		var value = 0;

		try
		{
			try
			{
				try
				{
					throw new InvalidOperationException();
				}
				finally
				{
					value = value * 10 + 1;
				}
			}
			finally
			{
				value = value * 10 + 2;
				ThrowReplacement();
			}
		}
		catch (ArgumentException)
		{
			value = value * 10 + 3;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ExceptionAfterReplacementCatch()
	{
		var value = 1;

		try
		{
			try
			{
				try
				{
					throw new InvalidOperationException();
				}
				finally
				{
					value += 2;
					throw new ArgumentException();
				}
			}
			catch (ArgumentException)
			{
				value += 4;
				throw new NotSupportedException();
			}
		}
		catch (NotSupportedException)
		{
			value += 8;
		}

		return value;
	}

	[MosaUnitTest]
	public static int NormalFinallyAfterReplacementCatch()
	{
		var value = 0;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value = value * 10 + 1;
				throw new ArgumentException();
			}
		}
		catch (ArgumentException)
		{
			try
			{
				value = value * 10 + 2;
			}
			finally
			{
				value = value * 10 + 3;
			}
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MosaUnitTest]
	public static int TwoEscapingCleanupsThenNormalFinally()
	{
		var value = 0;

		try
		{
			try
			{
				try
				{
					throw new InvalidOperationException();
				}
				finally
				{
					value = value * 10 + 1;
					throw new ArgumentException();
				}
			}
			finally
			{
				value = value * 10 + 2;
				throw new NotSupportedException();
			}
		}
		catch (NotSupportedException)
		{
			try
			{
				value = value * 10 + 3;
			}
			finally
			{
				value = value * 10 + 4;
			}
		}

		return value;
	}

	[MosaUnitTest]
	public static int ReplacementCaughtLocallyInsideOuterCleanup()
	{
		var value = 0;

		try
		{
			try
			{
				try
				{
					throw new InvalidOperationException();
				}
				finally
				{
					value = value * 10 + 1;
					throw new ArgumentException();
				}
			}
			finally
			{
				try
				{
					value = value * 10 + 2;
					throw new NotSupportedException();
				}
				catch (NotSupportedException)
				{
					value = value * 10 + 3;
				}
			}
		}
		catch (ArgumentException)
		{
			value = value * 10 + 4;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ReplacementPrefersLocalCatchOverOuterCatch()
	{
		var value = 0;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				try
				{
					value = value * 10 + 1;
					throw new ArgumentException();
				}
				catch (ArgumentException)
				{
					value = value * 10 + 2;
				}
			}
		}
		catch (ArgumentException)
		{
			value = -1;
		}
		catch (InvalidOperationException)
		{
			value = value * 10 + 3;
		}

		return value;
	}

	[MosaUnitTest]
	public static int DirectThrowExpressionFromFilter()
	{
		var value = 1;

		bool Filter()
		{
			throw new ArgumentException();
		}

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			catch (InvalidOperationException) when (Filter())
			{
				value = 20;
			}
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}
		catch (ArgumentException)
		{
			value = -1;
		}

		return value;
	}

	[MosaUnitTest]
	public static int ArrayBoundsThrowFromFilter()
	{
		var value = 1;
		var items = new int[1];
		var index = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			catch (InvalidOperationException) when (items[index] == 0)
			{
				value = 20;
			}
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}
		catch (IndexOutOfRangeException)
		{
			value = -1;
		}

		return value;
	}

	[MosaUnitTest]
	public static int LongComparisonBeforeThrowFromFilter()
	{
		var value = 1;
		long left = 1;
		long right = 2;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			catch (InvalidOperationException) when (left < right && ThrowArgumentFromLongComparisonFilter())
			{
				value = 20;
			}
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}
		catch (ArgumentException)
		{
			value = -1;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static bool ThrowArgumentFromLongComparisonFilter()
	{
		throw new ArgumentException();
	}

	[MosaUnitTest]
	public static int SimultaneousHelperCleanupsThenNormalFinally()
	{
		var value = 0;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value = value * 10 + 1;
				SimultaneousHelperCleanupBody(ref value);
				value = value * 10 + 9;
			}
		}
		catch (NotSupportedException)
		{
			try
			{
				value = value * 10 + 3;
			}
			finally
			{
				value = value * 10 + 4;
			}
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void SimultaneousHelperCleanupBody(ref int value)
	{
		try
		{
			throw new ArgumentException();
		}
		finally
		{
			value = value * 10 + 2;
			throw new NotSupportedException();
		}
	}

	[MosaUnitTest]
	public static int ThreeSimultaneousCleanupsThenRepeatedException()
	{
		var value = 0;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value = value * 10 + 1;
				ThreeCleanupMiddle(ref value);
				value = value * 10 + 9;
			}
		}
		catch (NotSupportedException)
		{
			value = value * 10 + 4;
			try
			{
				throw new ArgumentException();
			}
			catch (ArgumentException)
			{
				value = value * 10 + 5;
			}
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ThreeCleanupMiddle(ref int value)
	{
		try
		{
			throw new ArgumentException();
		}
		finally
		{
			value = value * 10 + 2;
			ThreeCleanupInner(ref value);
			value = value * 10 + 8;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ThreeCleanupInner(ref int value)
	{
		try
		{
			throw new ArgumentException();
		}
		finally
		{
			value = value * 10 + 3;
			throw new NotSupportedException();
		}
	}

	[MosaUnitTest]
	public static int HelperLocalCatchPreservesSuspendedCleanup()
	{
		var value = 0;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value = value * 10 + 1;
				HelperLocalCatchBody(ref value);
				value = value * 10 + 2;
				throw new NotSupportedException();
			}
		}
		catch (NotSupportedException)
		{
			value = value * 10 + 3;
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void HelperLocalCatchBody(ref int value)
	{
		try
		{
			ThrowReplacement();
		}
		catch (ArgumentException)
		{
			value = value * 10 + 4;
		}
	}

	[MosaUnitTest]
	public static int SameFrameNestedCleanupWithLocalCatch()
	{
		var value = 0;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				value = value * 10 + 1;
				try
				{
					try
					{
						throw new ArgumentException();
					}
					finally
					{
						value = value * 10 + 2;
						throw new NotSupportedException();
					}
				}
				catch (NotSupportedException)
				{
					value = value * 10 + 3;
				}

				value = value * 10 + 4;
			}
		}
		catch (NotSupportedException)
		{
			value = -1;
		}
		catch (InvalidOperationException)
		{
			value = value * 10 + 5;
		}

		return value;
	}

	[MosaUnitTest]
	public static int DeepActiveFilter()
	{
		var value = 1;

		try
		{
			throw new InvalidOperationException();
		}
		catch (InvalidOperationException) when (ThrowFromDeepFilter(1100))
		{
			value = -1;
		}
		catch (InvalidOperationException)
		{
			value += 2;
		}
		catch (ArgumentException)
		{
			value = -2;
		}

		return value;
	}

	[MosaUnitTest]
	public static int DeepActiveCleanup()
	{
		var value = 1;

		try
		{
			try
			{
				throw new InvalidOperationException();
			}
			finally
			{
				ThrowFromDeepCleanup(1100);
			}
		}
		catch (ArgumentException)
		{
			value += 4;
		}
		catch (InvalidOperationException)
		{
			value = -1;
		}

		return value;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static bool ThrowFromDeepFilter(int depth)
	{
		if (depth != 0)
			return ThrowFromDeepFilter(depth - 1);

		throw new ArgumentException();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ThrowFromDeepCleanup(int depth)
	{
		if (depth != 0)
		{
			ThrowFromDeepCleanup(depth - 1);
			return;
		}

		throw new ArgumentException();
	}
}
