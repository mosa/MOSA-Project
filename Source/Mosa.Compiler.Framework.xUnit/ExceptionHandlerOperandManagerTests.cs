// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Managers;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class ExceptionHandlerOperandManagerTests
{
	[Fact]
	public void GeneratedBlockAddedAfterSetupIsConservativelyProtected()
	{
		var blocks = new BasicBlocks();
		var outside = blocks.CreateBlock(50);
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		new Context(outside).AppendInstruction(IR.Move32, value, Operand.Constant32_1);
		new Context(outside).AppendInstruction(IR.Move32, registers.Allocate32(), value);
		var manager = CreateManager(true, blocks);

		Assert.False(manager.IsWithinHandler(value));
		var added = blocks.CreateBlock();
		new Context(added).AppendInstruction(IR.Move32, registers.Allocate32(), value);
		Assert.True(manager.IsWithinHandler(value));

		var laterValue = registers.Allocate32();
		new Context(added).AppendInstruction(IR.Move32, laterValue, Operand.Constant32_1);
		new Context(outside).AppendInstruction(IR.Move32, registers.Allocate32(), laterValue);
		Assert.True(manager.IsWithinHandler(laterValue));
	}

	[Theory]
	[InlineData(9, false)]
	[InlineData(10, true)]
	[InlineData(19, true)]
	[InlineData(20, true)]
	[InlineData(29, true)]
	[InlineData(30, true)]
	[InlineData(39, true)]
	[InlineData(40, false)]
	public void RecognizesFilterAndHandlerRanges(int label, bool expected)
	{
		var manager = CreateManager(true);
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock(label);
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		new Context(block).AppendInstruction(IR.Move32, value, Operand.Constant32_1);
		new Context(block).AppendInstruction(IR.Move32, registers.Allocate32(), value);

		Assert.Equal(expected, manager.IsWithinHandler(value));
	}

	[Fact]
	public void HandlerDefinitionAndHeadAreProtectedEvenWhenUseIsOutside()
	{
		var manager = CreateManager(true);
		var blocks = new BasicBlocks();
		var head = blocks.CreateBlock(50);
		blocks.AddTryHeadBlock(head);
		var outside = blocks.CreateBlock(51);
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		new Context(head).AppendInstruction(IR.Move32, value, Operand.Constant32_1);
		new Context(outside).AppendInstruction(IR.Move32, registers.Allocate32(), value);

		Assert.True(manager.IsWithinHandler(value));
	}

	[Fact]
	public void ResetAndUnprotectedMethodsDoNotReportHandlerOperands()
	{
		var manager = CreateManager(true);
		var registers = new VirtualRegisters(true);
		var block = new BasicBlocks().CreateBlock();
		var value = registers.Allocate32();
		new Context(block).AppendInstruction(IR.Move32, value, Operand.Constant32_1);
		new Context(block).AppendInstruction(IR.Move32, registers.Allocate32(), value);
		Assert.True(manager.IsWithinHandler(value));
		manager.Reset();
		Assert.False(manager.IsWithinHandler(value));
		manager.Setup(CreateMethodCompiler(false));
		Assert.False(manager.IsWithinHandler(value));
	}

	private static ExceptionHandlerOperandManager CreateManager(bool protectedRegions, BasicBlocks blocks = null)
	{
		var manager = new ExceptionHandlerOperandManager();
		manager.Setup(CreateMethodCompiler(protectedRegions, blocks));
		return manager;
	}

	private static MethodCompiler CreateMethodCompiler(bool protectedRegions, BasicBlocks blocks = null)
	{
		var method = (MosaMethod)RuntimeHelpers.GetUninitializedObject(typeof(MosaMethod));
		var handlers = new List<MosaExceptionHandler>
		{
			new(ExceptionHandlerType.Filter, 0, 10, 30, 40, null, 10)
		};
		typeof(MosaMethod).GetProperty(nameof(MosaMethod.ExceptionHandlers)).SetValue(method, handlers);
		var compiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<Method>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(compiler, method);
		typeof(MethodCompiler).GetField("<BasicBlocks>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(compiler, blocks ?? new BasicBlocks());
		typeof(MethodCompiler).GetProperty(nameof(MethodCompiler.HasProtectedRegions)).SetValue(compiler, protectedRegions);
		return compiler;
	}
}
