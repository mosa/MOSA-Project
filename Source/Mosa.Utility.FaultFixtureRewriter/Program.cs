// Copyright (c) MOSA Project. Licensed under the New BSD License.

using dnlib.DotNet;
using dnlib.DotNet.Emit;

if (args.Length != 1)
{
	Console.Error.WriteLine("Usage: Mosa.Utility.FaultFixtureRewriter <assembly>");
	return 2;
}

var path = Path.GetFullPath(args[0]);
var temporaryPath = Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}.fault-tmp");

try
{
	using (var module = ModuleDefMD.Load(path))
	{
		var type = module.GetTypes().SingleOrDefault(candidate => candidate.FullName == "Mosa.UnitTests.FlowControl.ExceptionFilterTests")
			?? throw new InvalidDataException($"Fault fixture type was not found in {path}.");

		Rewrite(type, "FaultException", expectedHandlers: 2);
		Rewrite(type, "FaultNormalLeave", expectedHandlers: 1);
		Rewrite(type, "FaultWithNestedCalls", expectedHandlers: 2);
		module.Write(temporaryPath);
	}

	File.Move(temporaryPath, path, true);
	return 0;
}
catch (Exception exception)
{
	Console.Error.WriteLine($"Fault fixture rewrite failed for {path}: {exception.Message}");
	if (File.Exists(temporaryPath))
		File.Delete(temporaryPath);
	return 1;
}

static void Rewrite(TypeDef type, string methodName, int expectedHandlers)
{
	var method = type.Methods.SingleOrDefault(candidate => candidate.Name == methodName && candidate.MethodSig != null
		&& candidate.MethodSig.Params.Count == 0 && candidate.MethodSig.RetType.ElementType == ElementType.I4)
		?? throw new InvalidDataException($"Fault fixture method {methodName} was not found or has an unexpected signature.");

	if (method.Body == null || method.Body.ExceptionHandlers.Count != expectedHandlers)
		throw new InvalidDataException($"Fault fixture method {methodName} has an unexpected body or clause count.");

	foreach (var handler in method.Body.ExceptionHandlers)
	{
		if (handler.HandlerType == ExceptionHandlerType.Fault)
			continue;

		if (handler.HandlerType != ExceptionHandlerType.Finally)
			continue;

		if (handler.TryStart == null || handler.TryEnd == null || handler.HandlerStart == null || handler.HandlerEnd == null)
			throw new InvalidDataException($"Fault fixture method {methodName} has an open clause boundary.");

		var instructions = method.Body.Instructions;
		var startIndex = instructions.IndexOf(handler.HandlerStart);
		var endIndex = instructions.IndexOf(handler.HandlerEnd);
		if (startIndex < 0 || endIndex <= startIndex)
			throw new InvalidDataException($"Fault fixture method {methodName} has invalid clause boundaries.");

		if (instructions[endIndex - 1].OpCode != OpCodes.Endfinally)
			throw new InvalidDataException($"Fault fixture method {methodName} does not end its finally clause with endfinally.");

		handler.HandlerType = ExceptionHandlerType.Fault;
	}

	if (method.Body.ExceptionHandlers.Any(handler => handler.HandlerType == ExceptionHandlerType.Finally)
		|| method.Body.ExceptionHandlers.Count(handler => handler.HandlerType == ExceptionHandlerType.Fault) != 1)
		throw new InvalidDataException($"Fault fixture method {methodName} must contain exactly one fault clause and no finally clause.");

	method.Body.KeepOldMaxStack = true;
}
