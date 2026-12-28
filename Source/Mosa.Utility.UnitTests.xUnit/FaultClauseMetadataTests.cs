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

		Assert.Equal(7, ExceptionFilterTests.FaultException());
		Assert.Equal(3, ExceptionFilterTests.FaultNormalLeave());
		Assert.Equal(7, ExceptionFilterTests.FaultWithNestedCalls());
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

	private static void AssertFault(TypeDef type, string methodName, int expectedHandlers)
	{
		var method = type.Methods.Single(candidate => candidate.Name == methodName);
		Assert.Equal(expectedHandlers, method.Body.ExceptionHandlers.Count);
		Assert.Single(method.Body.ExceptionHandlers, handler => handler.HandlerType == ExceptionHandlerType.Fault);
		Assert.DoesNotContain(method.Body.ExceptionHandlers, handler => handler.HandlerType == ExceptionHandlerType.Finally);
	}
}
