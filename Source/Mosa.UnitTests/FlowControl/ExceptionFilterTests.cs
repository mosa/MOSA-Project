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
}
