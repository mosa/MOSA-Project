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
		Rewrite(type, "FaultReplacementException", expectedHandlers: 3);
		RewriteDirectFilterThrow(type, "DirectThrowExpressionFromFilter");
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
		{
			if (instructions[endIndex - 1].OpCode != OpCodes.Throw && instructions[endIndex - 1].OpCode != OpCodes.Rethrow)
				throw new InvalidDataException($"Fault fixture method {methodName} has an unsupported finally terminator.");

			instructions.Insert(endIndex, Instruction.Create(OpCodes.Endfinally));
		}

		handler.HandlerType = ExceptionHandlerType.Fault;
	}

	if (method.Body.ExceptionHandlers.Any(handler => handler.HandlerType == ExceptionHandlerType.Finally)
		|| method.Body.ExceptionHandlers.Count(handler => handler.HandlerType == ExceptionHandlerType.Fault) != 1)
		throw new InvalidDataException($"Fault fixture method {methodName} must contain exactly one fault clause and no finally clause.");

	method.Body.KeepOldMaxStack = true;
}

static void RewriteDirectFilterThrow(TypeDef type, string methodName)
{
	var method = type.Methods.Single(candidate => candidate.Name == methodName);
	var filter = method.Body.ExceptionHandlers.Single(handler => handler.HandlerType == ExceptionHandlerType.Filter);
	var instructions = method.Body.Instructions;
	var filterIndex = instructions.IndexOf(filter.FilterStart);
	var handlerIndex = instructions.IndexOf(filter.HandlerStart);
	var endFilterIndex = handlerIndex - 1;
	if (filterIndex < 0 || endFilterIndex <= filterIndex || instructions[endFilterIndex].OpCode != OpCodes.Endfilter)
		throw new InvalidDataException($"Direct filter fixture {methodName} has invalid filter boundaries.");

	var body = instructions.Skip(filterIndex).Take(endFilterIndex - filterIndex).ToArray();
	if (body.Any(instruction => instruction.Operand is Instruction target
		&& (instructions.IndexOf(target) < filterIndex || instructions.IndexOf(target) > endFilterIndex)))
		throw new InvalidDataException($"Direct filter fixture {methodName} has a branch crossing the filter boundary.");
	if (!body.Any(instruction => instruction.OpCode == OpCodes.Call
		&& instruction.Operand is IMethod methodRef && methodRef.Name.String.Contains("g__Filter", StringComparison.Ordinal)))
		throw new InvalidDataException($"Direct filter fixture {methodName} has no local filter call to replace.");

	var argumentException = method.Module.CorLibTypes.GetTypeRef("System", "ArgumentException");
	var constructorRef = new MemberRefUser(method.Module, ".ctor", MethodSig.CreateInstance(method.Module.CorLibTypes.Void), argumentException);
	for (var index = 0; index < body.Length; index++)
	{
		body[index].OpCode = OpCodes.Nop;
		body[index].Operand = null;
	}
	body[0].OpCode = OpCodes.Newobj;
	body[0].Operand = constructorRef;
	body[1].OpCode = OpCodes.Throw;

	// The throw makes this result unreachable at runtime, but it gives stack
	// analyzers the value required by endfilter when the assembly is rewritten again.
	body[^1].OpCode = OpCodes.Ldc_I4_0;
	method.Body.KeepOldMaxStack = true;
}
