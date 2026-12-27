// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests.FlowControl;

public static class ExceptionFilterTests
{
	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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

	[MosaUnitTest(Platform = "x86")]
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
}
