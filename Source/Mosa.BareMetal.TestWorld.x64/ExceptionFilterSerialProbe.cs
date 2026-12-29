// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.UnitTests.FlowControl;

namespace Mosa.BareMetal.TestWorld.x64;

internal static class ExceptionFilterSerialProbe
{
	public static void Run()
	{
		Check("ThrowFilter", ExceptionFilterTests.ThrowFilter(), 3);
		Check("FalseFilter", ExceptionFilterTests.FalseFilter(), 3);
		Check("FilterOrder", ExceptionFilterTests.FilterOrder(), 3);
		Check("FilterWithFinally", ExceptionFilterTests.FilterWithFinally(), 10);
		Check("CrossFrameFilter", ExceptionFilterTests.CrossFrameFilter(), 10);
		Check("CrossFrameAcceptedFilter", ExceptionFilterTests.CrossFrameAcceptedFilter(), 7);
		Check("FaultException", ExceptionFilterTests.FaultException(), 7);
		Check("FaultNormalLeave", ExceptionFilterTests.FaultNormalLeave(), 3);
		Check("RepeatedFiltersAndCleanup", ExceptionFilterTests.RepeatedFiltersAndCleanup(), 15);
		Check("FilterChecksExceptionType", ExceptionFilterTests.FilterChecksExceptionType(), 3);
		Check("ThrowFromFilter", ExceptionFilterTests.ThrowFromFilter(), 3);
		Check("DirectThrowFromFilter", ExceptionFilterTests.DirectThrowFromFilter(), 3);
		Check("CatchInsideFilterHelper", ExceptionFilterTests.CatchInsideFilterHelper(), 3);
		Check("CleanupInsideThrowingFilter", ExceptionFilterTests.CleanupInsideThrowingFilter(), 7);
		Check("NestedFilterOrdering", ExceptionFilterTests.NestedFilterOrdering(), 7);
		Check("FilterWithNestedCalls", ExceptionFilterTests.FilterWithNestedCalls(), 5);
		Check("FaultWithNestedCalls", ExceptionFilterTests.FaultWithNestedCalls(), 7);
		Check("NestedCleanupOrder", ExceptionFilterTests.NestedCleanupOrder(), 123);
		Debug.WriteLine("exception_filter.completed passed=18");
		Debug.WriteLine("##PASS##");
	}

	private static void Check(string name, int actual, int expected)
	{
		if (actual != expected)
		{
			Debug.WriteLine("exception_filter.failed name=" + name + " expected=" + expected + " actual=" + actual);
			Debug.Fatal();
		}

		Debug.WriteLine("exception_filter.passed name=" + name);
	}
}
