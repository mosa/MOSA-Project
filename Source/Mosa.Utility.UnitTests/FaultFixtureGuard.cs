// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using Mosa.UnitTests;

namespace Mosa.Utility.UnitTests;

internal static class FaultFixtureGuard
{
	public static void Validate()
	{
		ValidateAssembly(typeof(MosaUnitTestAttribute).Assembly.Location);
	}

	internal static void ValidateAssembly(string path)
	{
		using var module = ModuleDefMD.Load(path);
		var type = module.GetTypes().SingleOrDefault(candidate => candidate.FullName == "Mosa.UnitTests.FlowControl.ExceptionFilterTests")
			?? throw new InvalidOperationException($"Fault fixture type is missing from {path}. Rebuild the test projects.");

		ValidateMethod(type, "FaultException", expectedHandlers: 2, path);
		ValidateMethod(type, "FaultNormalLeave", expectedHandlers: 1, path);
		ValidateMethod(type, "FaultWithNestedCalls", expectedHandlers: 2, path);
		ValidateMethod(type, "FaultReplacementException", expectedHandlers: 3, path);
	}

	internal static bool RequiresValidation(MethodInfo method)
	{
		return method.DeclaringType?.FullName == "Mosa.UnitTests.FlowControl.ExceptionFilterTests"
			&& (method.Name == "FaultException" || method.Name == "FaultNormalLeave"
				|| method.Name == "FaultWithNestedCalls" || method.Name == "FaultReplacementException");
	}

	private static void ValidateMethod(TypeDef type, string methodName, int expectedHandlers, string path)
	{
		var method = type.Methods.SingleOrDefault(candidate => candidate.Name == methodName)
			?? throw new InvalidOperationException($"Fault fixture method {methodName} is missing from {path}. Rebuild the test projects.");

		if (method.Body == null || method.Body.ExceptionHandlers.Count != expectedHandlers
			|| method.Body.ExceptionHandlers.Count(handler => handler.HandlerType == ExceptionHandlerType.Fault) != 1
			|| method.Body.ExceptionHandlers.Any(handler => handler.HandlerType == ExceptionHandlerType.Finally))
		{
			throw new InvalidOperationException($"Fault fixture method {methodName} in {path} is stale or has an unexpected clause layout. Rebuild the test projects so the fault fixture rewriter runs.");
		}
	}
}
