// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.UnitTests.FlowControl;

namespace Mosa.BareMetal.TestWorld.x64;

internal static class ExceptionFilterSerialProbe
{
	private static int passed;

	public static void Run()
	{
		passed = 0;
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
		Check("FilterWithInlinedHelper", ExceptionFilterTests.FilterWithInlinedHelper(), 5);
		Check("MultiPathFilterSharedReturn", ExceptionFilterTests.MultiPathFilterSharedReturn(), 3);
		Check("NestedFilterOrdering", ExceptionFilterTests.NestedFilterOrdering(), 7);
		Check("FilterWithNestedCalls", ExceptionFilterTests.FilterWithNestedCalls(), 5);
		Check("FaultWithNestedCalls", ExceptionFilterTests.FaultWithNestedCalls(), 7);
		Check("NestedCleanupOrder", ExceptionFilterTests.NestedCleanupOrder(), 123);
		Check("FinallyReplacementException", ExceptionFilterTests.FinallyReplacementException(), 7);
		Check("FinallyReplacementFromHelper", ExceptionFilterTests.FinallyReplacementFromHelper(), 7);
		Check("FaultReplacementException", ExceptionFilterTests.FaultReplacementException(), 7);
		Check("ReplacementRunsOuterCleanup", ExceptionFilterTests.ReplacementRunsOuterCleanup(), 123);
		Check("ReplacementCaughtInsideFinally", ExceptionFilterTests.ReplacementCaughtInsideFinally(), 15);
		Check("ReplacementCaughtInsideFinallyFromHelper", ExceptionFilterTests.ReplacementCaughtInsideFinallyFromHelper(), 15);
		Check("HelperCatchInsideActiveFinally", ExceptionFilterTests.HelperCatchInsideActiveFinally(), 123);
		Check("LocalCatchCallInsideActiveFinally", ExceptionFilterTests.LocalCatchCallInsideActiveFinally(), 15);
		Check("LocalCatchNoCallInsideActiveFinally", ExceptionFilterTests.LocalCatchNoCallInsideActiveFinally(), 15);
		Check("LocalCatchCallInsideActiveFinallyDepth1", ExceptionFilterTests.LocalCatchCallInsideActiveFinallyDepth1(), 15);
		Check("ReplacementAfterCompletedInnerCleanup", ExceptionFilterTests.ReplacementAfterCompletedInnerCleanup(), 123);
		Check("ReplacementAfterCompletedInnerCleanupFromHelper", ExceptionFilterTests.ReplacementAfterCompletedInnerCleanupFromHelper(), 123);
		Check("ExceptionAfterReplacementCatch", ExceptionFilterTests.ExceptionAfterReplacementCatch(), 15);
		Check("NormalFinallyAfterReplacementCatch", ExceptionFilterTests.NormalFinallyAfterReplacementCatch(), 123);
		Check("TwoEscapingCleanupsThenNormalFinally", ExceptionFilterTests.TwoEscapingCleanupsThenNormalFinally(), 1234);
		Check("ReplacementCaughtLocallyInsideOuterCleanup", ExceptionFilterTests.ReplacementCaughtLocallyInsideOuterCleanup(), 1234);
		Check("ReplacementPrefersLocalCatchOverOuterCatch", ExceptionFilterTests.ReplacementPrefersLocalCatchOverOuterCatch(), 123);
		Check("DirectThrowExpressionFromFilter", ExceptionFilterTests.DirectThrowExpressionFromFilter(), 3);
		Check("ArrayBoundsThrowFromFilter", ExceptionFilterTests.ArrayBoundsThrowFromFilter(), 3);
		Check("LongComparisonBeforeThrowFromFilter", ExceptionFilterTests.LongComparisonBeforeThrowFromFilter(), 3);
		Check("SimultaneousHelperCleanupsThenNormalFinally", ExceptionFilterTests.SimultaneousHelperCleanupsThenNormalFinally(), 1234);
		Check("ThreeSimultaneousCleanupsThenRepeatedException", ExceptionFilterTests.ThreeSimultaneousCleanupsThenRepeatedException(), 12345);
		Check("HelperLocalCatchPreservesSuspendedCleanup", ExceptionFilterTests.HelperLocalCatchPreservesSuspendedCleanup(), 1423);
		Check("SameFrameNestedCleanupWithLocalCatch", ExceptionFilterTests.SameFrameNestedCleanupWithLocalCatch(), 12345);
		Check("DeepActiveFilter", ExceptionFilterTests.DeepActiveFilter(), 3);
		Check("DeepActiveCleanup", ExceptionFilterTests.DeepActiveCleanup(), 5);
		Debug.WriteLine("exception_filter.completed passed=" + passed);
		Debug.WriteLine("##PASS##");
	}

	private static void Check(string name, int actual, int expected)
	{
		if (actual != expected)
		{
			Debug.WriteLine("exception_filter.failed name=" + name + " expected=" + expected + " actual=" + actual);
			Debug.Fatal();
		}

		passed++;
		Debug.WriteLine("exception_filter.passed name=" + name);
	}
}
