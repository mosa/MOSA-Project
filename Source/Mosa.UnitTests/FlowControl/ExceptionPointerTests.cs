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

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Throw(Exception exception)
	{
		throw exception;
	}
}
