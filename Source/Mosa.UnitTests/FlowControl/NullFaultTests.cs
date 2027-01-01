// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.FlowControl;

public static class NullFaultTests
{
	private sealed class Value
	{
		public int Number;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Read(Value value) => value.Number;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Write(Value value) => value.Number = 17;

	[MosaUnitTest(Platform = "x86")]
	public static bool ReadAndWriteAreCaught()
	{
		Value value = null;
		var caughtRead = false;
		var caughtWrite = false;

		try
		{
			Read(value);
		}
		catch (NullReferenceException)
		{
			caughtRead = true;
		}

		try
		{
			Write(value);
		}
		catch (NullReferenceException)
		{
			caughtWrite = true;
		}

		return caughtRead && caughtWrite;
	}
}
