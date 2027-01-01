// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using Mosa.UnitTests.FlowControl;
using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public sealed class FaultClauseMetadataTests
{
	[Fact]
	public void BuildOutputsContainFaultClausesAndExpectedHostResults()
	{
		using var module = ModuleDefMD.Load(typeof(ExceptionFilterTests).Assembly.Location);
		var type = module.GetTypes().Single(candidate => candidate.FullName == "Mosa.UnitTests.FlowControl.ExceptionFilterTests");
		AssertFault(type, "FaultException", expectedHandlers: 2);
		AssertFault(type, "FaultNormalLeave", expectedHandlers: 1);
		AssertFault(type, "FaultWithNestedCalls", expectedHandlers: 2);
		AssertFault(type, "FaultReplacementException", expectedHandlers: 3);
		AssertDirectFilterThrow(type, "DirectThrowExpressionFromFilter");

		Assert.Equal(7, ExceptionFilterTests.FaultException());
		Assert.Equal(3, ExceptionFilterTests.FaultNormalLeave());
		Assert.Equal(7, ExceptionFilterTests.FaultWithNestedCalls());
		Assert.Equal(7, ExceptionFilterTests.FaultReplacementException());
		Assert.Equal(7, ExceptionFilterTests.FinallyReplacementException());
		Assert.Equal(7, ExceptionFilterTests.FinallyReplacementFromHelper());
		Assert.Equal(123, ExceptionFilterTests.ReplacementRunsOuterCleanup());
		Assert.Equal(15, ExceptionFilterTests.ReplacementCaughtInsideFinally());
		Assert.Equal(15, ExceptionFilterTests.ReplacementCaughtInsideFinallyFromHelper());
		Assert.Equal(123, ExceptionFilterTests.ReplacementAfterCompletedInnerCleanup());
		Assert.Equal(123, ExceptionFilterTests.ReplacementAfterCompletedInnerCleanupFromHelper());
		Assert.Equal(15, ExceptionFilterTests.ExceptionAfterReplacementCatch());
		Assert.Equal(123, ExceptionFilterTests.NormalFinallyAfterReplacementCatch());
		Assert.Equal(1234, ExceptionFilterTests.TwoEscapingCleanupsThenNormalFinally());
		Assert.Equal(1234, ExceptionFilterTests.ReplacementCaughtLocallyInsideOuterCleanup());
		Assert.Equal(123, ExceptionFilterTests.ReplacementPrefersLocalCatchOverOuterCatch());
		Assert.Equal(123, ExceptionFilterTests.HelperCatchInsideActiveFinally());
		Assert.Equal(15, ExceptionFilterTests.LocalCatchCallInsideActiveFinally());
		Assert.Equal(3, ExceptionFilterTests.MultiPathFilterSharedReturn());
		Assert.Equal(5, ExceptionFilterTests.FilterWithInlinedHelper());
		Assert.Equal(3, ExceptionFilterTests.DirectThrowExpressionFromFilter());
		Assert.Equal(3, ExceptionFilterTests.ArrayBoundsThrowFromFilter());
		Assert.Equal(3, ExceptionFilterTests.LongComparisonBeforeThrowFromFilter());
		Assert.Equal(1234, ExceptionFilterTests.SimultaneousHelperCleanupsThenNormalFinally());
		Assert.Equal(12345, ExceptionFilterTests.ThreeSimultaneousCleanupsThenRepeatedException());
		Assert.Equal(1423, ExceptionFilterTests.HelperLocalCatchPreservesSuspendedCleanup());
		Assert.Equal(12345, ExceptionFilterTests.SameFrameNestedCleanupWithLocalCatch());
		Assert.Equal(3, ExceptionFilterTests.DeepActiveFilter());
		Assert.Equal(5, ExceptionFilterTests.DeepActiveCleanup());
	}

	[Fact]
	public void MethodOnlyDiscoveryValidatesFaultFixtures()
	{
		Assert.Single(Discovery.DiscoverUnitTests("ExceptionFilterTests.FaultNormalLeave"));
		Assert.Single(Discovery.DiscoverUnitTests("ExceptionFilterTests.FaultException"));
		Assert.True(FaultFixtureGuard.RequiresValidation(typeof(ExceptionFilterTests).GetMethod("FaultNormalLeave", BindingFlags.Public | BindingFlags.Static)));
		Assert.False(FaultFixtureGuard.RequiresValidation(typeof(ExceptionFilterTests).GetMethod("ThrowFilter", BindingFlags.Public | BindingFlags.Static)));
	}

	[Fact]
	public void GuardRejectsFinallyOnlyFixture()
	{
		var path = Path.Combine(Path.GetTempPath(), $"MosaFaultGuard-{Guid.NewGuid():N}.dll");
		var mutatedPath = path + ".mutated";
		try
		{
			File.Copy(typeof(ExceptionFilterTests).Assembly.Location, path);
			using (var module = ModuleDefMD.Load(path))
			{
				var type = module.GetTypes().Single(candidate => candidate.FullName == "Mosa.UnitTests.FlowControl.ExceptionFilterTests");
				var method = type.Methods.Single(candidate => candidate.Name == "FaultNormalLeave");
				foreach (var handler in method.Body.ExceptionHandlers)
					handler.HandlerType = ExceptionHandlerType.Finally;
				foreach (var candidate in type.Methods)
				{
					if (candidate.Body != null)
						candidate.Body.KeepOldMaxStack = true;
				}
				module.Write(mutatedPath);
			}

			var exception = Assert.Throws<InvalidOperationException>(() => FaultFixtureGuard.ValidateAssembly(mutatedPath));
			Assert.Contains("stale or has an unexpected clause layout", exception.Message);
		}
		finally
		{
			File.Delete(path);
			File.Delete(mutatedPath);
		}
	}

	private static void AssertDirectFilterThrow(TypeDef type, string methodName)
	{
		var method = type.Methods.Single(candidate => candidate.Name == methodName);
		var filter = method.Body.ExceptionHandlers.Single(handler => handler.HandlerType == ExceptionHandlerType.Filter);
		var instructions = method.Body.Instructions;
		var filterIndex = instructions.IndexOf(filter.FilterStart);
		var endFilterIndex = instructions.IndexOf(filter.HandlerStart) - 1;
		Assert.Equal(OpCodes.Endfilter, instructions[endFilterIndex].OpCode);
		Assert.Equal(OpCodes.Ldc_I4_0, instructions[endFilterIndex - 1].OpCode);
		Assert.Contains(instructions.Skip(filterIndex).Take(endFilterIndex - filterIndex), instruction => instruction.OpCode == OpCodes.Throw);
		Assert.DoesNotContain(instructions.Skip(filterIndex).Take(endFilterIndex - filterIndex), instruction => instruction.OpCode == OpCodes.Call);
	}

	private static void AssertFault(TypeDef type, string methodName, int expectedHandlers)
	{
		var method = type.Methods.Single(candidate => candidate.Name == methodName);
		Assert.Equal(expectedHandlers, method.Body.ExceptionHandlers.Count);
		Assert.Single(method.Body.ExceptionHandlers, handler => handler.HandlerType == ExceptionHandlerType.Fault);
		Assert.DoesNotContain(method.Body.ExceptionHandlers, handler => handler.HandlerType == ExceptionHandlerType.Finally);
	}
}
