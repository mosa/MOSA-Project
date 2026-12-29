// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.FlowControl;

public static class UnhandledTerminationTests
{
	[MosaUnitTest(ExpectTermination = true, ExpectedTerminationTrace = 0x0000000000020301)]
	public static void NestedCleanupEscapesUnhandled()
	{
		TerminationTrace.Arm<InvalidOperationException>(1);
		try
		{
			NestedCleanup();
		}
		finally
		{
			TerminationTrace.Record(2);
		}
	}

	[MosaUnitTest(ExpectTermination = true, ExpectedTerminationTrace = 0x0000000000000201)]
	public static void ReplacementExceptionEscapesCleanup()
	{
		TerminationTrace.Arm<NotSupportedException>(1);
		try
		{
			throw new InvalidOperationException();
		}
		finally
		{
			TerminationTrace.Record(2);
			throw new NotSupportedException();
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void NestedCleanup()
	{
		try
		{
			throw new InvalidOperationException();
		}
		finally
		{
			TerminationTrace.Record(3);
		}
	}
}
