// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.FlowControl;

public static class ExceptionPointerTests
{
	[MosaUnitTest]
	public static bool CaughtExceptionRetainsIdentity()
	{
		var expected = new InvalidOperationException();
		try
		{
			Throw(expected);
		}
		catch (InvalidOperationException actual)
		{
			return ReferenceEquals(expected, actual);
		}

		return false;
	}

	[MosaUnitTest]
	public static bool ThrowAcrossFramesRunsFinallyAndPreservesIdentity()
	{
		var expected = new InvalidOperationException();
		var state = new int[1];

		try
		{
			ThrowWithFinally(expected, state);
		}
		catch (InvalidOperationException actual)
		{
			return ReferenceEquals(expected, actual) && state[0] == 3;
		}

		return false;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ThrowWithFinally(Exception exception, int[] state)
	{
		try
		{
			state[0] = 1;
			Throw(exception);
		}
		finally
		{
			state[0] += 2;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Throw(Exception exception)
	{
		throw exception;
	}
}
