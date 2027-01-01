// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class CILDecoderRethrowTests
{
	[Fact]
	public void NestedRethrowUsesInnermostHandlerExceptionWithoutPoppingStack()
	{
		var blocks = new BasicBlocks();
		var outerHandler = blocks.CreateBlock(100);
		var innerHandler = blocks.CreateBlock(120);
		var rethrowBlock = blocks.CreateBlock(130);
		var registers = new VirtualRegisters(true);
		var outerException = registers.AllocateObject();
		var innerException = registers.AllocateObject();
		var stage = new CILDecoderStage();
		var method = (MosaMethod)RuntimeHelpers.GetUninitializedObject(typeof(MosaMethod));
		var handlers = new List<MosaExceptionHandler>
		{
			new(ExceptionHandlerType.Exception, 0, 200, 100, 180, null, null),
			new(ExceptionHandlerType.Exception, 110, 115, 120, 140, null, null),
			new(ExceptionHandlerType.Finally, 0, 200, 200, 220, null, null)
		};
		SetAutoProperty(method, nameof(MosaMethod.ExceptionHandlers), handlers);
		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetAutoProperty(methodCompiler, nameof(MethodCompiler.Method), method);
		SetAutoProperty(methodCompiler, nameof(MethodCompiler.BasicBlocks), blocks);
		SetAutoProperty(methodCompiler, nameof(MethodCompiler.VirtualRegisters), registers);
		SetAutoProperty(stage, "MethodCompiler", methodCompiler, typeof(BaseMethodCompilerStage));
		SetAutoProperty(stage, "BasicBlocks", blocks, typeof(BaseMethodCompilerStage));
		var exceptionEntries = typeof(CILDecoderStage).GetField("ExceptionStackEntries", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stage);
		var stackEntry = typeof(CILDecoderStage).GetNestedType("StackEntry", BindingFlags.NonPublic);
		var entries = (System.Collections.IDictionary)exceptionEntries;
		const BindingFlags constructorFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		entries.Add(outerHandler, Activator.CreateInstance(stackEntry, constructorFlags, null, [outerException], null));
		entries.Add(innerHandler, Activator.CreateInstance(stackEntry, constructorFlags, null, [innerException], null));
		var context = new Context(rethrowBlock.AfterFirst);
		context.SetInstruction(IR.Nop);
		var rethrow = typeof(CILDecoderStage).GetMethod("Rethrow", BindingFlags.Instance | BindingFlags.NonPublic);

		var result = (bool)rethrow.Invoke(stage, [context, 130]);

		Assert.True(result);
		var throwNode = context.Node;
		Assert.Same(IR.Throw, throwNode.Instruction);
		Assert.Null(throwNode.Result);
		Assert.Same(innerException, throwNode.Operand1);
	}

	[Fact]
	public void RethrowOutsideCatchHandlerIsRejected()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock(50);
		var stage = new CILDecoderStage();
		var method = (MosaMethod)RuntimeHelpers.GetUninitializedObject(typeof(MosaMethod));
		SetAutoProperty(method, nameof(MosaMethod.ExceptionHandlers), new List<MosaExceptionHandler>
		{
			new(ExceptionHandlerType.Finally, 0, 100, 100, 120, null, null)
		});
		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetAutoProperty(methodCompiler, nameof(MethodCompiler.Method), method);
		SetAutoProperty(methodCompiler, nameof(MethodCompiler.BasicBlocks), blocks);
		SetAutoProperty(stage, "MethodCompiler", methodCompiler, typeof(BaseMethodCompilerStage));
		SetAutoProperty(stage, "BasicBlocks", blocks, typeof(BaseMethodCompilerStage));
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Nop);
		var rethrow = typeof(CILDecoderStage).GetMethod("Rethrow", BindingFlags.Instance | BindingFlags.NonPublic);

		var exception = Assert.Throws<TargetInvocationException>(() => rethrow.Invoke(stage, [context, 50]));

		var compilerException = Assert.IsType<CompilerException>(exception.InnerException);
		Assert.Contains("Rethrow requires an active exception handler", compilerException.Message);
	}

	private static void SetAutoProperty(object instance, string name, object value, Type type = null)
	{
		(type ?? instance.GetType()).GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
