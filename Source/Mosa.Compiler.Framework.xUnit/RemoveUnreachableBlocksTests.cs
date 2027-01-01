// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Transforms.BasicBlocks;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class RemoveUnreachableBlocksTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RetainedProtectedBlocksKeepTheirCompilerGeneratedSuccessors(bool protectedMethod)
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreatePrologueBlock();
		var retained = blocks.CreateBlock(10);
		var producer = blocks.CreateBlock();
		var bridge = blocks.CreateBlock();
		var consumer = blocks.CreateBlock(20);
		var unrelated = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var result = registers.Allocate32();
		new Context(retained).AppendInstruction(IR.Jmp, producer);
		var producerContext = new Context(producer);
		producerContext.AppendInstruction(IR.Move32, value, Operand.Constant32_1);
		producerContext.AppendInstruction(IR.Jmp, bridge);
		new Context(bridge).AppendInstruction(IR.Jmp, consumer);
		new Context(consumer).AppendInstruction(IR.Move32, result, value);
		new Context(unrelated).AppendInstruction(IR.Move32, registers.Allocate32(), Operand.Constant32_1);

		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetProperty(nameof(MethodCompiler.HasProtectedRegions)).SetValue(methodCompiler, protectedMethod);
		var transform = new Transform { BasicBlocks = blocks };
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, methodCompiler);

		RemoveUnreachableBlocks.Instance.Process(transform);

		Assert.True(entry.IsHeadBlock);
		Assert.Equal(protectedMethod, value.IsDefined);
		Assert.Equal(protectedMethod, value.IsUsed);
		Assert.Equal(protectedMethod, producer.NextBlocks.Contains(bridge));
		Assert.True(unrelated.IsCompletelyEmpty);
	}
}
