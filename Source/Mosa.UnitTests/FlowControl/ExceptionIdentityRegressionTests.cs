// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests.FlowControl;

public static class ExceptionIdentityRegressionTests
{
	[MosaUnitTest]
	public static bool CatchPreservesThrownReference()
	{
		var expected = new Exception();
		try
		{
			throw expected;
		}
		catch (Exception caught)
		{
			return ReferenceEquals(expected, caught);
		}
	}
}
